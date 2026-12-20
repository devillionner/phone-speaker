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

    /// Returns true if the virtual screen is (now) to the right of the main screen.
    public static bool PlaceVirtualOnRight()
    {
        try
        {
            string? primary = null, virt = null;
            for (int i = 0; ; i++)
            {
                var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
                if ((dd.StateFlags & ATTACHED_TO_DESKTOP) == 0) continue;
                var desc = dd.DeviceString ?? "";
                bool isVirtual = desc.Contains("Virtual Display", StringComparison.OrdinalIgnoreCase) ||
                                 desc.Contains("MttVDD", StringComparison.OrdinalIgnoreCase) ||
                                 desc.Contains("IddSample", StringComparison.OrdinalIgnoreCase);
                if ((dd.StateFlags & PRIMARY_DEVICE) != 0) primary = dd.DeviceName;
                else if (isVirtual) virt = dd.DeviceName;
            }
            if (primary == null || virt == null) return false;

            var pm = NewDevMode();
            if (!EnumDisplaySettings(primary, ENUM_CURRENT_SETTINGS, ref pm)) return false;
            var vm = NewDevMode();
            if (!EnumDisplaySettings(virt, ENUM_CURRENT_SETTINGS, ref vm)) return false;

            int wantX = pm.dmPositionX + pm.dmPelsWidth;
            int wantY = pm.dmPositionY;
            var mode = PickMode(virt);
            bool posOk = vm.dmPositionX == wantX && vm.dmPositionY == wantY;
            bool sizeOk = mode == null || (vm.dmPelsWidth == mode.Value.w && vm.dmPelsHeight == mode.Value.h);
            if (posOk && sizeOk) return true;

            vm.dmFields = DM_POSITION;
            vm.dmPositionX = wantX;
            vm.dmPositionY = wantY;
            if (!sizeOk)
            {
                vm.dmFields |= DM_PELSWIDTH | DM_PELSHEIGHT;
                vm.dmPelsWidth = mode!.Value.w;
                vm.dmPelsHeight = mode.Value.h;
            }
            int r = ChangeDisplaySettingsEx(virt, ref vm, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
            if (r != 0 && !sizeOk)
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
            return true;
        }
        catch
        {
            return false;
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
