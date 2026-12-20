using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace PhoneSpeaker;

internal sealed record MonitorInfo(int Index, int Left, int Top, int Width, int Height, bool Primary);

internal static class Monitors
{
    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    public static void MakeDpiAware()
    {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { /* older Windows */ }
    }

    public static List<MonitorInfo> GetAll()
    {
        var raw = new List<(int l, int t, int w, int h, bool p)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref RECT r, IntPtr d) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
            if (GetMonitorInfo(h, ref mi))
            {
                var rc = mi.rcMonitor;
                raw.Add((rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top, (mi.dwFlags & 1) != 0));
            }
            return true;
        }, IntPtr.Zero);

        // Stable order: primary first, then left-to-right.
        return raw.OrderByDescending(m => m.p).ThenBy(m => m.l).ThenBy(m => m.t)
                  .Select((m, i) => new MonitorInfo(i, m.l, m.t, m.w, m.h, m.p)).ToList();
    }

    public static string Json()
    {
        var sb = new StringBuilder("[");
        var list = GetAll();
        for (int i = 0; i < list.Count; i++)
        {
            var m = list[i];
            if (i > 0) sb.Append(',');
            sb.Append($"{{\"index\":{m.Index},\"width\":{m.Width},\"height\":{m.Height},\"primary\":{(m.Primary ? "true" : "false")}}}");
        }
        return sb.Append(']').ToString();
    }
}

/// Captures one monitor ~30 times a second and sends JPEG frames to a receiver.
internal static class VideoStreamer
{
    public static void Run(QueuedSink sink, int screenIndex, int maxWidth, long quality)
    {
        try
        {
            var monitors = Monitors.GetAll();
            if (monitors.Count == 0) { sink.Kill(); return; }
            var m = monitors[Math.Clamp(screenIndex, 0, monitors.Count - 1)];

            int sw = m.Width, sh = m.Height;
            int ow = Math.Min(Math.Max(320, maxWidth), sw);
            int oh = (int)Math.Round(sh * (ow / (double)sw));
            if (oh % 2 == 1) oh--;
            bool scale = ow != sw;

            using var src = new Bitmap(sw, sh, PixelFormat.Format32bppRgb);
            using var gs = Graphics.FromImage(src);
            using var dst = new Bitmap(scale ? ow : 1, scale ? oh : 1, PixelFormat.Format24bppRgb);
            using var gd = Graphics.FromImage(dst);
            gd.InterpolationMode = InterpolationMode.Bilinear;
            gd.CompositingMode = CompositingMode.SourceCopy;
            gd.PixelOffsetMode = PixelOffsetMode.HighSpeed;

            var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
            using var ep = new EncoderParameters(1);
            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);

            using var ms = new MemoryStream();
            var clock = Stopwatch.StartNew();
            const double frameMs = 1000.0 / 30;
            double next = 0;

            while (!sink.IsDead)
            {
                try
                {
                    gs.CopyFromScreen(m.Left, m.Top, 0, 0, new Size(sw, sh), CopyPixelOperation.SourceCopy);
                    CursorPainter.Draw(gs, m.Left, m.Top, sw, sh);
                }
                catch
                {
                    // e.g. lock screen or UAC prompt — try again shortly
                    Thread.Sleep(250);
                    continue;
                }

                Image frame = src;
                if (scale)
                {
                    gd.DrawImage(src, new Rectangle(0, 0, ow, oh), 0, 0, sw, sh, GraphicsUnit.Pixel);
                    frame = dst;
                }

                ms.SetLength(0);
                frame.Save(ms, codec, ep);
                sink.Send(ms.ToArray());

                next += frameMs;
                double now = clock.Elapsed.TotalMilliseconds;
                if (next > now) Thread.Sleep((int)(next - now));
                else next = now;
            }
        }
        catch (Exception ex)
        {
            Program.Status("Помилка захоплення екрана: " + ex.Message);
            sink.Kill();
        }
    }
}

/// Draws the current mouse cursor onto a captured frame (screen capture itself doesn't include it).
internal static class CursorPainter
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CURSORINFO
    {
        public int cbSize;
        public int flags;
        public IntPtr hCursor;
        public POINT ptScreenPos;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorInfo(ref CURSORINFO info);

    [DllImport("user32.dll")]
    private static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO info);

    [DllImport("user32.dll")]
    private static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr hIcon, int cx, int cy,
                                          int step, IntPtr brush, int flags);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    private const int CURSOR_SHOWING = 0x1;
    private const int DI_NORMAL = 0x3;

    [ThreadStatic] private static IntPtr cachedCursor;
    [ThreadStatic] private static int hotX, hotY;

    public static void Draw(Graphics g, int left, int top, int width, int height)
    {
        var ci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
        if (!GetCursorInfo(ref ci) || (ci.flags & CURSOR_SHOWING) == 0 || ci.hCursor == IntPtr.Zero) return;

        int x = ci.ptScreenPos.X - left;
        int y = ci.ptScreenPos.Y - top;
        if (x < -64 || y < -64 || x > width + 64 || y > height + 64) return; // cursor is on another screen

        if (ci.hCursor != cachedCursor)
        {
            hotX = hotY = 0;
            if (GetIconInfo(ci.hCursor, out var ii))
            {
                hotX = ii.xHotspot;
                hotY = ii.yHotspot;
                if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
            }
            cachedCursor = ci.hCursor;
        }

        var hdc = g.GetHdc();
        try
        {
            DrawIconEx(hdc, x - hotX, y - hotY, ci.hCursor, 0, 0, 0, IntPtr.Zero, DI_NORMAL);
        }
        finally
        {
            g.ReleaseHdc(hdc);
        }
    }
}
