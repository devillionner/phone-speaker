using System.Runtime.InteropServices;

namespace PhoneSpeaker;

/// Places the virtual monitor to the right of the main screen, so windows can be dragged onto it.
internal static class DisplayLayout
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel;
        public int dmPelsWidth;
        public int dmPelsHeight;
        public int dmDisplayFlags;
        public int dmDisplayFrequency;
        public int dmICMMethod;
        public int dmICMIntent;
        public int dmMediaType;
        public int dmDitherType;
        public int dmReserved1;
        public int dmReserved2;
        public int dmPanningWidth;
        public int dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string? device, int index, ref DISPLAY_DEVICE dd, int flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsEx(string? device, IntPtr dm, IntPtr hwnd, int flags, IntPtr param);

    private const int ATTACHED_TO_DESKTOP = 0x1;
    private const int PRIMARY_DEVICE = 0x4;
    private const int ENUM_CURRENT_SETTINGS = -1;
    private const int DM_POSITION = 0x20;
    private const int DM_PELSWIDTH = 0x80000;
    private const int DM_PELSHEIGHT = 0x100000;
    private const int CDS_UPDATEREGISTRY = 0x1;
    private const int CDS_NORESET = 0x10000000;

    private static (string? primary, string? virt, bool virtAttached) FindDevices()
    {
        string? primary = null, virt = null;
        bool attached = false;
        for (int i = 0; ; i++)
        {
            var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
            var desc = dd.DeviceString ?? "";
            bool isVirtual = desc.Contains("Virtual Display", StringComparison.OrdinalIgnoreCase) ||
                             desc.Contains("MttVDD", StringComparison.OrdinalIgnoreCase) ||
                             desc.Contains("IddSample", StringComparison.OrdinalIgnoreCase);
            bool isAttached = (dd.StateFlags & ATTACHED_TO_DESKTOP) != 0;
            if ((dd.StateFlags & PRIMARY_DEVICE) != 0) primary = dd.DeviceName;
            else if (isVirtual && (virt == null || (isAttached && !attached)))
            {
                virt = dd.DeviceName;
                attached = isAttached;
            }
        }
        return (primary, virt, attached);
    }

    /// Attaches the virtual monitor (if needed) at 1920×1080, to the right of the main screen.
    /// Returns true if it is attached and placed. Works without admin rights.
    public static bool AttachVirtualOnRight()
    {
        try
        {
            var (primary, virt, attached) = FindDevices();
            if (primary == null || virt == null) return false;

            var pm = NewDevMode();
            if (!EnumDisplaySettings(primary, ENUM_CURRENT_SETTINGS, ref pm)) return false;
            int wantX = pm.dmPositionX + pm.dmPelsWidth;
            int wantY = pm.dmPositionY;
            var mode = PickMode(virt);

            var vm = NewDevMode();
            bool haveCurrent = attached && EnumDisplaySettings(virt, ENUM_CURRENT_SETTINGS, ref vm);
            if (haveCurrent)
            {
                bool posOk = vm.dmPositionX == wantX && vm.dmPositionY == wantY;
                bool sizeOk = mode == null || (vm.dmPelsWidth == mode.Value.w && vm.dmPelsHeight == mode.Value.h);
                if (posOk && sizeOk) return true;
            }
            else
            {
                vm = NewDevMode();
            }

            var size = mode ?? (haveCurrent && vm.dmPelsWidth > 0 ? (vm.dmPelsWidth, vm.dmPelsHeight) : (1920, 1080));
            vm.dmFields = DM_POSITION | DM_PELSWIDTH | DM_PELSHEIGHT;
            vm.dmPositionX = wantX;
            vm.dmPositionY = wantY;
            vm.dmPelsWidth = size.Item1;
            vm.dmPelsHeight = size.Item2;
            int r = ChangeDisplaySettingsEx(virt, ref vm, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
            if (r != 0 && haveCurrent)
            {
                // resolution refused — at least fix the position
                EnumDisplaySettings(virt, ENUM_CURRENT_SETTINGS, ref vm);
                vm.dmFields = DM_POSITION;
                vm.dmPositionX = wantX;
                vm.dmPositionY = wantY;
                r = ChangeDisplaySettingsEx(virt, ref vm, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
            }
            if (r != 0) return false;
            ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
            return FindDevices().virtAttached;
        }
        catch
        {
            return false;
        }
    }

    /// Picks the virtual monitor's resolution closest to the given aspect ratio (width / height) — so the picture
    /// fills the phone's screen. Returns the new size, or null if nothing changed.
    public static (int w, int h)? FitAspect(double aspect)
    {
        try
        {
            var (primary, virt, attached) = FindDevices();
            if (primary == null || virt == null || !attached || aspect < 0.3 || aspect > 4) return null;
            var vm = NewDevMode();
            if (!EnumDisplaySettings(virt, ENUM_CURRENT_SETTINGS, ref vm)) return null;

            var modes = new List<(int w, int h)>();
            for (int i = 0; i < 4000; i++)
            {
                var m = NewDevMode();
                if (!EnumDisplaySettings(virt, i, ref m)) break;
                if (m.dmPelsWidth >= 1024 && m.dmPelsHeight >= 600 && m.dmPelsWidth <= 2560 && !modes.Contains((m.dmPelsWidth, m.dmPelsHeight)))
                    modes.Add((m.dmPelsWidth, m.dmPelsHeight));
            }
            if (modes.Count == 0) return null;
            var best = modes
                .OrderBy(m => Math.Abs(Math.Log(m.w / (double)m.h / aspect)))
                .ThenBy(m => Math.Abs(m.h - 1080))
                .First();
            if (best.w == vm.dmPelsWidth && best.h == vm.dmPelsHeight) return null;

            var pm = NewDevMode();
            EnumDisplaySettings(primary, ENUM_CURRENT_SETTINGS, ref pm);
            vm.dmFields = DM_POSITION | DM_PELSWIDTH | DM_PELSHEIGHT;
            vm.dmPelsWidth = best.w;
            vm.dmPelsHeight = best.h;
            vm.dmPositionX = pm.dmPositionX + pm.dmPelsWidth;
            vm.dmPositionY = pm.dmPositionY;
            if (ChangeDisplaySettingsEx(virt, ref vm, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero) != 0) return null;
            ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
            return best;
        }
        catch
        {
            return null;
        }
    }

    /// Removes the virtual monitor from the desktop (like "Disconnect this display"); windows move to the laptop screen.
    public static void DetachVirtual()
    {
        try
        {
            var (_, virt, attached) = FindDevices();
            if (virt == null || !attached) return;
            var vm = NewDevMode();
            vm.dmFields = DM_POSITION | DM_PELSWIDTH | DM_PELSHEIGHT;
            vm.dmPositionX = 0;
            vm.dmPositionY = 0;
            vm.dmPelsWidth = 0;
            vm.dmPelsHeight = 0;
            ChangeDisplaySettingsEx(virt, ref vm, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
            ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
        }
        catch
        {
            // best effort
        }
    }

    /// Best resolution for a phone in landscape: 1920×1080 if offered, else the largest 16:9 mode up to 1920 wide.
    private static (int w, int h)? PickMode(string device)
    {
        var modes = new List<(int w, int h)>();
        for (int i = 0; i < 2000; i++)
        {
            var m = NewDevMode();
            if (!EnumDisplaySettings(device, i, ref m)) break;
            modes.Add((m.dmPelsWidth, m.dmPelsHeight));
        }
        if (modes.Contains((1920, 1080))) return (1920, 1080);
        var wide = modes.Where(m => m.w <= 1920 && m.h > 0 && Math.Abs(m.w / (double)m.h - 16.0 / 9) < 0.02)
                        .OrderByDescending(m => m.w).ToList();
        return wide.Count > 0 ? wide[0] : null;
    }

    private static DEVMODE NewDevMode() => new()
    {
        dmDeviceName = "",
        dmFormName = "",
        dmSize = (short)Marshal.SizeOf<DEVMODE>(),
    };
}
