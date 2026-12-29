using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace PhoneSpeaker;

internal sealed record MonitorInfo(int Index, int Left, int Top, int Width, int Height, bool Primary, string Device);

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
        var raw = new List<(int l, int t, int w, int h, bool p, string d)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref RECT r, IntPtr d) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
            if (GetMonitorInfo(h, ref mi))
            {
                var rc = mi.rcMonitor;
                raw.Add((rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top, (mi.dwFlags & 1) != 0, mi.szDevice));
            }
            return true;
        }, IntPtr.Zero);

        // Stable order: primary first, then left-to-right.
        return raw.OrderByDescending(m => m.p).ThenBy(m => m.l).ThenBy(m => m.t)
                  .Select((m, i) => new MonitorInfo(i, m.l, m.t, m.w, m.h, m.p, m.d)).ToList();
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

/// Captures one monitor ~30 times a second and sends frames to a receiver:
/// H.264 (via ffmpeg, hardware encoder when available) or JPEG as a fallback.
/// Message format: [1 byte type: 0 = JPEG, 1 = H.264 frame, 2 = H.264 keyframe][8 bytes capture time, ms][data]
internal static class VideoStreamer
{
    public static void Run(QueuedSink sink, int screenIndex, int maxWidth, string codec, Action reconnect)
    {
        try
        {
            var monitors = Monitors.GetAll();
            if (monitors.Count == 0) { sink.Kill(); return; }
            var m = monitors[Math.Clamp(screenIndex, 0, monitors.Count - 1)];

            int sw = m.Width, sh = m.Height;
            int ow = Math.Min(Math.Max(320, maxWidth), sw);
            int oh = (int)Math.Round(sh * (ow / (double)sw));
            ow -= ow % 2;
            oh -= oh % 2;

            var enc = Ffmpeg.Encoder;
            if (codec == "h264" && enc != null) RunH264(sink, m, ow, oh, enc);
            else RunJpeg(sink, m, ow, oh, maxWidth > 1280 ? 75L : 70L);

            // Closing or opening the lid moves the screens around: the phone reconnects and gets the new layout.
            if (!sink.IsDead && !StillThere(m)) reconnect();
        }
        catch (Exception ex)
        {
            Program.Status("Помилка захоплення екрана: " + ex.Message);
        }
        sink.Kill();
    }

    private static bool StillThere(MonitorInfo m) => Monitors.GetAll().Any(x => x with { Index = m.Index } == m);

    public static byte[] Pack(byte type, double ts, byte[] data, int length)
    {
        var msg = new byte[9 + length];
        msg[0] = type;
        BitConverter.GetBytes(ts).CopyTo(msg, 1);
        Buffer.BlockCopy(data, 0, msg, 9, length);
        return msg;
    }

    /// Grabs frames at 30 fps until the receiver goes away; frame(bitmap, captureTimeMs) handles each one.
    private static void CaptureLoop(QueuedSink sink, MonitorInfo m, int ow, int oh, Action<Bitmap, double> frame)
    {
        int sw = m.Width, sh = m.Height;
        bool scale = ow != sw || oh != sh;
        using var src = new Bitmap(sw, sh, PixelFormat.Format32bppRgb);
        using var gs = Graphics.FromImage(src);
        using var dst = new Bitmap(scale ? ow : 1, scale ? oh : 1, PixelFormat.Format32bppRgb);
        using var gd = Graphics.FromImage(dst);
        gd.InterpolationMode = InterpolationMode.Bilinear;
        gd.CompositingMode = CompositingMode.SourceCopy;
        gd.PixelOffsetMode = PixelOffsetMode.HighSpeed;

        var clock = Stopwatch.StartNew();
        const double frameMs = 1000.0 / 30;
        double next = 0, check = 1000;
        while (!sink.IsDead)
        {
            if (clock.Elapsed.TotalMilliseconds >= check)
            {
                if (!StillThere(m)) return;
                check += 1000;
            }

            double ts;
            try
            {
                gs.CopyFromScreen(m.Left, m.Top, 0, 0, new Size(sw, sh), CopyPixelOperation.SourceCopy);
                ts = Clock.Ms;
                CursorPainter.Draw(gs, m.Left, m.Top, sw, sh);
            }
            catch
            {
                Thread.Sleep(250); // lock screen, UAC prompt…
                continue;
            }
            if (scale) gd.DrawImage(src, new Rectangle(0, 0, ow, oh), 0, 0, sw, sh, GraphicsUnit.Pixel);
            frame(scale ? dst : src, ts);

            next += frameMs;
            double now = clock.Elapsed.TotalMilliseconds;
            if (next > now) Thread.Sleep((int)(next - now));
            else next = now;
        }
    }

    private static void RunJpeg(QueuedSink sink, MonitorInfo m, int ow, int oh, long quality)
    {
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var ep = new EncoderParameters(1);
        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
        using var ms = new MemoryStream();
        CaptureLoop(sink, m, ow, oh, (bmp, ts) =>
        {
            ms.SetLength(0);
            bmp.Save(ms, codec, ep);
            sink.Send(Pack(0, ts, ms.GetBuffer(), (int)ms.Length));
        });
    }

    private static void RunH264(QueuedSink sink, MonitorInfo m, int ow, int oh, string enc)
    {
        var psi = new ProcessStartInfo(Ffmpeg.ExePath,
            $"-hide_banner -loglevel error -f rawvideo -pix_fmt bgra -s {ow}x{oh} -r 30 -i pipe:0 " +
            $"{Ffmpeg.EncoderArgs(enc, ow)} -bsf:v h264_metadata=aud=insert -flush_packets 1 -f h264 pipe:1")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var p = Process.Start(psi)!;
        var stdin = p.StandardInput.BaseStream;
        var times = new System.Collections.Concurrent.ConcurrentQueue<double>();
        string lastError = "";
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) lastError = e.Data; };
        p.BeginErrorReadLine();

        var reader = new Thread(() =>
        {
            var splitter = new AnnexBSplitter();
            var buf = new byte[1 << 16];
            bool waitKey = false;
            try
            {
                var outStream = p.StandardOutput.BaseStream;
                int n;
                while ((n = outStream.Read(buf, 0, buf.Length)) > 0)
                {
                    splitter.Push(buf, n, (au, key) =>
                    {
                        times.TryDequeue(out var ts);
                        if (waitKey && !key) return;          // a frame was dropped: wait for the next keyframe
                        bool sent = sink.Send(Pack(key ? (byte)2 : (byte)1, ts, au, au.Length));
                        waitKey = !sent;
                    });
                }
            }
            catch { /* ffmpeg stopped */ }
            if (!sink.IsDead && lastError.Length > 0) Program.Status("Кодер відео зупинився: " + lastError);
            sink.Kill();
        }) { IsBackground = true };
        reader.Start();

        byte[]? raw = null;
        try
        {
            CaptureLoop(sink, m, ow, oh, (bmp, ts) =>
            {
                var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
                var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                try
                {
                    int row = bmp.Width * 4;
                    raw ??= new byte[row * bmp.Height];
                    if (data.Stride == row)
                    {
                        Marshal.Copy(data.Scan0, raw, 0, raw.Length);
                    }
                    else
                    {
                        for (int y = 0; y < bmp.Height; y++)
                            Marshal.Copy(data.Scan0 + y * data.Stride, raw, y * row, row);
                    }
                }
                finally
                {
                    bmp.UnlockBits(data);
                }
                times.Enqueue(ts);
                stdin.Write(raw, 0, raw.Length);
                stdin.Flush();
            });
        }
        catch
        {
            // ffmpeg exited or the receiver went away
        }
        finally
        {
            try { stdin.Close(); } catch { /* ignore */ }
            if (!p.WaitForExit(1500)) { try { p.Kill(); } catch { /* ignore */ } }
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
