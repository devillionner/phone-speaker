using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace PhoneSpeaker;

/// Sends the sound of every app that has a window on the streamed screen to VB-CABLE (→ iPhone),
/// and gives it back to the normal speakers when its window leaves that screen.
/// Uses Windows' per-app output setting (the same one as Settings → Volume mixer → app → Output device).
internal static class WindowAudioRouter
{
    private static readonly object gate = new();
    private static MonitorInfo? target;
    private static readonly Dictionary<string, int> routed = new(StringComparer.OrdinalIgnoreCase); // exe path → pid
    private static IAudioPolicyConfigFactory? factory;
    private static bool started;

    private static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe", "ApplicationFrameHost.exe", "TextInputHost.exe", "ShellExperienceHost.exe",
        "StartMenuExperienceHost.exe", "SearchHost.exe", "PhoneSpeaker.exe",
    };

    public static void SetTarget(MonitorInfo? monitor)
    {
        lock (gate) target = monitor;
        if (!started)
        {
            started = true;
            new Thread(Loop) { IsBackground = true }.Start();
            ExitHooks.Add(ClearAll);
        }
    }

    public static void ClearAll()
    {
        lock (gate)
        {
            foreach (var exe in routed.Keys.ToList()) Release(exe);
            routed.Clear();
            Settings.Set("routed", "");
        }
    }

    private static void Loop()
    {
        RoInitialize(1);
        try
        {
            factory = CreateFactory();
        }
        catch (Exception ex)
        {
            Program.Status("Ця версія Windows не дає перемикати звук окремих програм: " + ex.Message);
            return;
        }

        // Undo routes left over from a previous run that was not closed properly.
        foreach (var exe in Settings.Get("routed", "").Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var pid = LivePid(exe, 0);
            if (pid != 0) SetEndpoint(pid, null);
        }
        Settings.Set("routed", "");

        while (true)
        {
            try
            {
                MonitorInfo? t;
                lock (gate) t = target;
                var want = t == null ? new Dictionary<string, int>() : AppsOnMonitor(t);
                var cableId = AudioRouting.CableRenderId();

                lock (gate)
                {
                    if (cableId != null)
                    {
                        foreach (var (exe, pid) in want)
                        {
                            if (routed.ContainsKey(exe)) continue;
                            if (SetEndpoint(pid, cableId))
                            {
                                routed[exe] = pid;
                                Program.Status($"🔊 {Path.GetFileNameWithoutExtension(exe)} → звук на айфоні");
                            }
                        }
                    }
                    foreach (var exe in routed.Keys.Where(e => !want.ContainsKey(e)).ToList())
                    {
                        Release(exe);
                        routed.Remove(exe);
                        Program.Status($"🔊 {Path.GetFileNameWithoutExtension(exe)} → звук на ноутбуці");
                    }
                    Settings.Set("routed", string.Join("|", routed.Keys));
                }
            }
            catch
            {
                // keep going
            }
            Thread.Sleep(700);
        }
    }

    private static void Release(string exe)
    {
        var pid = LivePid(exe, routed.TryGetValue(exe, out var p) ? p : 0);
        if (pid != 0) SetEndpoint(pid, null);
    }

    private static int LivePid(string exe, int preferred)
    {
        try
        {
            if (preferred != 0 && string.Equals(ExePath(preferred), exe, StringComparison.OrdinalIgnoreCase)) return preferred;
            foreach (var proc in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
            {
                if (string.Equals(ExePath(proc.Id), exe, StringComparison.OrdinalIgnoreCase)) return proc.Id;
            }
        }
        catch { /* ignore */ }
        return 0;
    }

    private static bool SetEndpoint(int pid, string? mmDeviceId)
    {
        if (factory == null) return false;
        IntPtr h = IntPtr.Zero;
        try
        {
            if (mmDeviceId != null)
            {
                var full = @"\\?\SWD#MMDEVAPI#" + mmDeviceId + "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
                WindowsCreateString(full, (uint)full.Length, out h);
            }
            int a = factory.SetPersistedDefaultAudioEndpoint((uint)pid, 0 /*render*/, 1 /*multimedia*/, h);
            int b = factory.SetPersistedDefaultAudioEndpoint((uint)pid, 0 /*render*/, 0 /*console*/, h);
            return a == 0 && b == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (h != IntPtr.Zero) WindowsDeleteString(h);
        }
    }

    // ---- which apps have a window on the monitor ----

    private static Dictionary<string, int> AppsOnMonitor(MonitorInfo m)
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int self = Environment.ProcessId;
        EnumWindows((hwnd, _) =>
        {
            try
            {
                if (!IsWindowVisible(hwnd) || IsIconic(hwnd) || GetWindowTextLength(hwnd) == 0) return true;
                if (DwmGetWindowAttribute(hwnd, 14 /*DWMWA_CLOAKED*/, out int cloaked, 4) == 0 && cloaked != 0) return true;

                var mon = MonitorFromWindow(hwnd, 0 /*MONITOR_DEFAULTTONULL*/);
                if (mon == IntPtr.Zero) return true;
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (!GetMonitorInfo(mon, ref mi)) return true;
                var r = mi.rcMonitor;
                if (r.Left != m.Left || r.Top != m.Top || r.Right - r.Left != m.Width || r.Bottom - r.Top != m.Height) return true;

                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == 0 || pid == self) return true;
                var exe = ExePath((int)pid);
                if (exe == null || Skip.Contains(Path.GetFileName(exe))) return true;
                result.TryAdd(exe, (int)pid);
            }
            catch { /* ignore this window */ }
            return true;
        }, IntPtr.Zero);
        return result;
    }

    private static string? ExePath(int pid)
    {
        var h = OpenProcess(0x1000 /*PROCESS_QUERY_LIMITED_INFORMATION*/, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    // ---- Windows' per-app audio policy (undocumented; same approach as EarTrumpet) ----

    private static IAudioPolicyConfigFactory CreateFactory()
    {
        const string cls = "Windows.Media.Internal.AudioPolicyConfig";
        WindowsCreateString(cls, (uint)cls.Length, out var hcls);
        try
        {
            var iid = typeof(IAudioPolicyConfigFactory).GUID;
            int hr = RoGetActivationFactory(hcls, ref iid, out var ptr);
            if (hr != 0) throw new COMException("RoGetActivationFactory", hr);
            try
            {
                return (IAudioPolicyConfigFactory)Marshal.GetObjectForIUnknown(ptr);
            }
            finally
            {
                Marshal.Release(ptr);
            }
        }
        finally
        {
            WindowsDeleteString(hcls);
        }
    }

    // Windows 10 21H2+ / Windows 11 layout. Declared as IUnknown with the 3 IInspectable slots first.
    [ComImport, Guid("ab3d4648-e242-459f-b02f-541c70306324"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioPolicyConfigFactory
    {
        [PreserveSig] int GetIids(IntPtr a, IntPtr b);
        [PreserveSig] int GetRuntimeClassName(IntPtr a);
        [PreserveSig] int GetTrustLevel(IntPtr a);
        [PreserveSig] int add_CtxVolumeChange();
        [PreserveSig] int remove_CtxVolumeChanged();
        [PreserveSig] int add_RingerVibrateStateChanged();
        [PreserveSig] int remove_RingerVibrateStateChange();
        [PreserveSig] int SetVolumeGroupGainForId();
        [PreserveSig] int GetVolumeGroupGainForId();
        [PreserveSig] int GetActiveVolumeGroupForEndpointId();
        [PreserveSig] int GetVolumeGroupsForEndpoint();
        [PreserveSig] int GetCurrentVolumeContext();
        [PreserveSig] int SetVolumeGroupMuteForId();
        [PreserveSig] int GetVolumeGroupMuteForId();
        [PreserveSig] int SetRingerVibrateState();
        [PreserveSig] int GetRingerVibrateState();
        [PreserveSig] int SetPreferredChatApplication();
        [PreserveSig] int ResetPreferredChatApplication();
        [PreserveSig] int GetPreferredChatApplication();
        [PreserveSig] int GetCurrentChatApplications();
        [PreserveSig] int add_ChatContextChanged();
        [PreserveSig] int remove_ChatContextChanged();
        [PreserveSig] int SetPersistedDefaultAudioEndpoint(uint processId, int flow, int role, IntPtr deviceId);
        [PreserveSig] int GetPersistedDefaultAudioEndpoint(uint processId, int flow, int role, out IntPtr deviceId);
        [PreserveSig] int ClearAllPersistedApplicationDefaultEndpoints();
    }

    [DllImport("combase.dll")] private static extern int RoInitialize(int initType);
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, out IntPtr factory);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string src, uint length, out IntPtr hstring);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(IntPtr hstring);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }
}

/// Decides where sound goes, based on the two choices on the iPhone page.
internal static class SoundMode
{
    public static string Sound
    {
        get
        {
            var s = Settings.Get("sound", "");
            if (s == "phone" || s == "laptop") return s;
            return Settings.Get("allsound", "1") == "0" ? "laptop" : "phone";
        }
    }

    /// sound: "phone" or "laptop". show: monitor index, "none" (sound only) or "auto".
    public static void Apply(string sound, string show)
    {
        if (sound != "phone" && sound != "laptop") sound = "phone";
        Settings.Set("sound", sound);

        var monitors = Monitors.GetAll();
        MonitorInfo? perWindow = null;
        bool everything = false;
        if (sound == "phone")
        {
            if (show == "auto") perWindow = monitors.FirstOrDefault(m => !m.Primary);
            else if (int.TryParse(show, out var i) && i >= 0 && i < monitors.Count && !monitors[i].Primary) perWindow = monitors[i];
            everything = perWindow == null; // laptop-screen copy or sound only: send all sound
        }

        WindowAudioRouter.SetTarget(perWindow);
        AudioRouting.Set(everything);

        Program.Status(sound == "laptop"
            ? "Звук: весь на ноутбуці."
            : everything
                ? "Звук: весь звук ноутбука йде на айфон."
                : "Звук: програми, чиї вікна на другому екрані, звучать на айфоні; решта — на ноутбуці.");
    }
}
