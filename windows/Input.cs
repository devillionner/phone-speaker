using System.Globalization;
using System.Runtime.InteropServices;

namespace PhoneSpeaker;

/// Touches on the iPhone → mouse actions on the streamed screen.
internal static class RemoteInput
{
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, int data, IntPtr extra);

    private const uint LeftDown = 0x0002, LeftUp = 0x0004, RightDown = 0x0008, RightUp = 0x0010, Wheel = 0x0800, HWheel = 0x01000;

    /// t = click | dclick | rclick | wheel | hwheel | move; x, y = 0..1 on the picture; d = wheel delta; s = screen index.
    public static void Handle(Dictionary<string, string> q)
    {
        var monitors = Monitors.GetAll();
        if (monitors.Count == 0) return;
        int si = q.TryGetValue("s", out var sv) && int.TryParse(sv, out var i) ? i : 0;
        var m = monitors[Math.Clamp(si, 0, monitors.Count - 1)];
        double x = Num(q, "x"), y = Num(q, "y");
        int px = m.Left + (int)Math.Round(Math.Clamp(x, 0, 1) * (m.Width - 1));
        int py = m.Top + (int)Math.Round(Math.Clamp(y, 0, 1) * (m.Height - 1));
        var type = q.TryGetValue("t", out var tv) ? tv : "";

        SetCursorPos(px, py);
        switch (type)
        {
            case "click":
                mouse_event(LeftDown, 0, 0, 0, IntPtr.Zero);
                mouse_event(LeftUp, 0, 0, 0, IntPtr.Zero);
                break;
            case "dclick":
                for (int k = 0; k < 2; k++)
                {
                    mouse_event(LeftDown, 0, 0, 0, IntPtr.Zero);
                    mouse_event(LeftUp, 0, 0, 0, IntPtr.Zero);
                }
                break;
            case "rclick":
                mouse_event(RightDown, 0, 0, 0, IntPtr.Zero);
                mouse_event(RightUp, 0, 0, 0, IntPtr.Zero);
                break;
            case "wheel":
            case "hwheel":
                int d = (int)Math.Clamp(Num(q, "d"), -2400, 2400);
                if (d != 0) mouse_event(type == "wheel" ? Wheel : HWheel, 0, 0, d, IntPtr.Zero);
                break;
        }
    }

    private static double Num(Dictionary<string, string> q, string key) =>
        q.TryGetValue(key, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : 0;
}
