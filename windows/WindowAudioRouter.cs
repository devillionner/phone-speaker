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
    private static readonly Dictionary<string, HashSet<int>> routed = new(StringComparer.OrdinalIgnoreCase); // exe path → routed pids
    private static IAudioPolicyConfigFactory? factory;
    private static bool factoryFailed;
    private static bool routingFailed; // Windows refused to switch apps' sound; the factory stays usable for giving it back
    private static bool closing;
    private static readonly HashSet<string> pending = new(StringComparer.OrdinalIgnoreCase); // apps still to be given back (were not running)
    private static int failures;
    private static readonly object factoryGate = new();

    /// False when this Windows version doesn't allow switching the sound of single apps.
    public static bool EnsureFactory()
    {
        lock (factoryGate) if (routingFailed) return false;
        return HasFactory();
    }

    private static bool HasFactory()
    {
        lock (factoryGate)
        {
            if (factory != null) return true;
            if (factoryFailed) return false;
            try
            {
                RoInitialize(1);
                factory = CreateFactory();
                return true;
            }
            catch (Exception ex)
            {
                factoryFailed = true;
                Program.Status("Ця версія Windows не дає перемикати звук окремих програм (" + ex.Message + ") — весь звук піде на телефон.");
                return false;
            }
        }
    }

    /// Used by the watchdog: undo per-app routes left by a PhoneSpeaker that was killed.
    public static void RecoverLeftovers()
    {
        var list = Settings.Get("routed", "").Split('|', StringSplitOptions.RemoveEmptyEntries);
        if (!HasFactory()) return;
        ResetCableRoutes();
        foreach (var exe in list)
        {
            foreach (var proc in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
            {
                try { SetEndpoint(proc.Id, null); } catch { /* ignore */ }
            }
            var root = AppRoot(exe);
            if (root == null) continue;
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    var path = ExePath(proc.Id);
                    if (path != null && path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) SetEndpoint(proc.Id, null);
                }
                catch { /* ignore */ }
            }
        }
        Settings.Set("routed", string.Join("|", list.Where(e => LivePid(e, 0) == 0))); // closed apps: retried on next start
    }
    private static bool started;
    private static readonly HashSet<string> laptopOverride = new(StringComparer.OrdinalIgnoreCase); // apps on the iPhone screen the user sent back to the laptop
    private static string? topApp; // topmost app window on the iPhone screen
    private static readonly Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe", "ApplicationFrameHost.exe", "TextInputHost.exe", "ShellExperienceHost.exe",
        "StartMenuExperienceHost.exe", "SearchHost.exe", "PhoneSpeaker.exe",
    };

    public static void SetTarget(MonitorInfo? monitor)
    {
        lock (gate)
        {
            target = monitor;
            if (monitor == null) topApp = null;
        }
        if (!started)
        {
            started = true;
            new Thread(Loop) { IsBackground = true }.Start();
            ExitHooks.Add(ClearAll);
        }
    }

    /// Topmost app on the iPhone screen: (display name, true = its sound is on the iPhone). null = no app there / mode off.
    public static (string name, bool onPhone)? TopAppState()
    {
        lock (gate)
        {
            if (target == null || topApp == null) return null;
            return (DisplayName(topApp), !laptopOverride.Contains(topApp));
        }
    }

    /// Switches the sound of the topmost app on the iPhone screen between iPhone and laptop.
    public static void ToggleTopApp()
    {
        lock (gate)
        {
            if (target == null || topApp == null) return;
            if (!laptopOverride.Remove(topApp)) laptopOverride.Add(topApp);
        }
    }

    private static string DisplayName(string exe)
    {
        if (names.TryGetValue(exe, out var n)) return n;
        try
        {
            var d = FileVersionInfo.GetVersionInfo(exe).FileDescription;
            n = string.IsNullOrWhiteSpace(d) ? Path.GetFileNameWithoutExtension(exe) : d.Trim();
        }
        catch
        {
            n = Path.GetFileNameWithoutExtension(exe);
        }
        return names[exe] = n;
    }

    public static void ClearAll()
    {
        lock (gate)
        {
            closing = true; // the loop must not send sound to the phone again while we are exiting
            ReleaseAll();
            ResetCableRoutes();
        }
    }

    /// Call under gate.
    private static void ReleaseAll()
    {
        foreach (var exe in routed.Keys.ToList())
        {
            if (!Release(exe)) pending.Add(exe);
        }
        routed.Clear();
        SaveRouted();
    }

    private static void SaveRouted() => Settings.Set("routed", string.Join("|", routed.Keys.Union(pending, StringComparer.OrdinalIgnoreCase)));

    /// Gives back every running app whose own output device is still VB-CABLE, including ones we lost track of.
    private static void ResetCableRoutes()
    {
        if (factory == null) return;
        var cableId = AudioRouting.CableRenderId();
        if (cableId == null) return;
        foreach (var proc in Process.GetProcesses())
        {
            using (proc)
            {
                var id = GetEndpoint(proc.Id);
                if (id != null && id.Contains(cableId, StringComparison.OrdinalIgnoreCase)) SetEndpoint(proc.Id, null);
            }
        }
    }

    private static string? GetEndpoint(int pid)
    {
        if (factory == null || pid == 0) return null;
        IntPtr h = IntPtr.Zero;
        try
        {
            if (factory.GetPersistedDefaultAudioEndpoint((uint)pid, 0 /*render*/, 1 /*multimedia*/, out h) != 0 || h == IntPtr.Zero) return null;
            var buffer = WindowsGetStringRawBuffer(h, out var length);
            return Marshal.PtrToStringUni(buffer, (int)length);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (h != IntPtr.Zero) WindowsDeleteString(h);
        }
    }

    private static void Loop()
    {
        if (!EnsureFactory())
        {
            SoundMode.Reapply();
            return;
        }

        // Undo routes left over from a previous run that was not closed properly.
        lock (gate)
        {
            pending.UnionWith(Settings.Get("routed", "").Split('|', StringSplitOptions.RemoveEmptyEntries));
            ResetCableRoutes();
        }

        while (true)
        {
            try
            {
                MonitorInfo? t;
                lock (gate) t = target;
                // Where that screen is now: with the lid closed it is the only one and moves to 0,0.
                if (t != null) t = Monitors.GetAll().FirstOrDefault(m => m.Device == t.Device);
                var onScreen = t == null ? new Dictionary<string, int>() : AppsOnMonitor(t);
                var cableId = AudioRouting.CableRenderId();
                Dictionary<string, int> want;
                lock (gate)
                {
                    topApp = onScreen.Keys.FirstOrDefault(); // EnumWindows goes top-to-bottom, so the first one is on top
                    laptopOverride.RemoveWhere(e => !onScreen.ContainsKey(e)); // left the iPhone screen → back to default next time
                    want = onScreen.Where(kv => !laptopOverride.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
                }

                // Browsers and many apps play sound from helper processes with the same .exe — find them too.
                var audioPids = want.Count == 0 ? new Dictionary<string, HashSet<int>>() : AudioSessionPids(want);

                lock (gate)
                {
                    if (closing) return;
                    foreach (var exe in pending.ToList())
                    {
                        if (want.ContainsKey(exe)) { pending.Remove(exe); continue; }
                        var pid = LivePid(exe, 0);
                        if (pid != 0 && SetEndpoint(pid, null)) pending.Remove(exe);
                    }
                    if (cableId != null)
                    {
                        foreach (var (exe, windowPid) in want)
                        {
                            var pids = new HashSet<int> { windowPid };
                            if (audioPids.TryGetValue(exe, out var extra)) pids.UnionWith(extra);
                            bool isNew = !routed.TryGetValue(exe, out var done);
                            done ??= new HashSet<int>();
                            foreach (var pid in pids)
                            {
                                if (done.Contains(pid)) continue;
                                if (SetEndpoint(pid, cableId)) { done.Add(pid); failures = 0; }
                                else if (++failures >= 6)
                                {
                                    lock (factoryGate) routingFailed = true;
                                    if (done.Count > 0) routed[exe] = done;
                                    ReleaseAll();
                                    Program.Status("Windows не дає перемкнути звук окремої програми — переходжу на режим «весь звук на телефон».");
                                    SoundMode.Reapply();
                                    return;
                                }
                            }
                            if (done.Count > 0)
                            {
                                routed[exe] = done;
                                if (isNew) Program.Status($"🔊 {Path.GetFileNameWithoutExtension(exe)} → звук на телефоні");
                            }
                        }
                    }
                    foreach (var exe in routed.Keys.Where(e => !want.ContainsKey(e)).ToList())
                    {
                        if (!Release(exe)) pending.Add(exe);
                        routed.Remove(exe);
                        Program.Status($"🔊 {Path.GetFileNameWithoutExtension(exe)} → звук на ноутбуці");
                    }
                    SaveRouted();
                }
            }
            catch
            {
                // keep going
            }
            Thread.Sleep(700);
        }
    }

    /// false = the app has no running process, so Windows can't be told yet.
    private static bool Release(string exe)
    {
        bool any = false;
        if (routed.TryGetValue(exe, out var pids))
        {
            foreach (var pid in pids)
            {
                if (ExePath(pid) != null && SetEndpoint(pid, null)) any = true;
            }
        }
        if (!any)
        {
            var pid = LivePid(exe, 0);
            any = pid != 0 && SetEndpoint(pid, null);
        }
        return any;
    }

    /// Folder that holds an app: the package folder for Store apps, otherwise the .exe's folder.
    private static string? AppRoot(string exe)
    {
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (exe.StartsWith(win + "\\", StringComparison.OrdinalIgnoreCase)) return null; // never group system processes
        const string store = "\\WindowsApps\\";
        int i = exe.IndexOf(store, StringComparison.OrdinalIgnoreCase);
        if (i >= 0)
        {
            int end = exe.IndexOf('\\', i + store.Length);
            return end > 0 ? exe[..(end + 1)] : null;
        }
        var dir = Path.GetDirectoryName(exe);
        return dir == null ? null : dir + "\\";
    }

    /// pids of processes that currently have an audio session and belong to one of the given apps
    /// (same .exe, or another .exe from the same app folder — e.g. Apple Music plays through AMPLibraryAgent.exe).
    private static Dictionary<string, HashSet<int>> AudioSessionPids(Dictionary<string, int> windows)
    {
        var exes = windows.Keys.ToList();
        var parents = ParentMap();
        var roots = new List<(string root, string exe)>();
        foreach (var e in exes)
        {
            var r = AppRoot(e);
            if (r != null) roots.Add((r, e));
        }
        var result = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var en = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            foreach (var dev in en.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.DeviceState.Active))
            {
                try
                {
                    var mgr = dev.AudioSessionManager;
                    mgr.RefreshSessions();
                    var sessions = mgr.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        int pid = (int)sessions[i].GetProcessID;
                        if (pid == 0) continue;
                        var sexe = ExePath(pid);
                        if (sexe == null) continue;
                        string? owner = exes.FirstOrDefault(x => string.Equals(x, sexe, StringComparison.OrdinalIgnoreCase));
                        if (owner == null)
                        {
                            foreach (var (root, exe) in roots)
                            {
                                if (sexe.StartsWith(root, StringComparison.OrdinalIgnoreCase)) { owner = exe; break; }
                            }
                        }
                        if (owner == null)
                        {
                            // started by the window's process (child, grandchild, …)
                            int cur = pid;
                            for (int depth = 0; depth < 12 && owner == null && parents.TryGetValue(cur, out var parent) && parent != 0 && parent != cur; depth++)
                            {
                                foreach (var (exe, wpid) in windows)
                                {
                                    if (wpid == parent) { owner = exe; break; }
                                }
                                cur = parent;
                            }
                        }
                        if (owner == null) continue;
                        if (!result.TryGetValue(owner, out var set)) result[owner] = set = new HashSet<int>();
                        set.Add(pid);
                    }
                }
                catch { /* skip this device */ }
            }
        }
        catch { /* ignore */ }
        return result;
    }

    private static Dictionary<int, int> ParentMap()
    {
        var map = new Dictionary<int, int>();
        var snap = CreateToolhelp32Snapshot(0x2 /*TH32CS_SNAPPROCESS*/, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return map;
        try
        {
            var pe = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
            if (Process32First(snap, ref pe))
            {
                do { map[(int)pe.th32ProcessID] = (int)pe.th32ParentProcessID; }
                while (Process32Next(snap, ref pe));
            }
        }
        finally
        {
            CloseHandle(snap);
        }
        return map;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [DllImport("kernel32.dll")] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] private static extern bool Process32First(IntPtr snap, ref PROCESSENTRY32 pe);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] private static extern bool Process32Next(IntPtr snap, ref PROCESSENTRY32 pe);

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
                if (r.Left != m.Left || r.Top != m.Top) return true; // the size changes when the screen is fitted to the phone — match by position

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
    [DllImport("combase.dll")] private static extern IntPtr WindowsGetStringRawBuffer(IntPtr hstring, out uint length);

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

    private static string lastShow = "auto";

    public static void Reapply() => Apply(Sound, lastShow);

    /// sound: "phone" or "laptop". show: monitor index, "none" (sound only) or "auto".
    public static void Apply(string sound, string show)
    {
        lastShow = show;
        if (sound != "phone" && sound != "laptop") sound = "phone";
        Settings.Set("sound", sound);

        var monitors = Monitors.GetAll();
        MonitorInfo? perWindow = null;
        bool everything = false;
        if (sound == "phone")
        {
            if (show == "auto") perWindow = monitors.FirstOrDefault(m => !m.Primary);
            else if (int.TryParse(show, out var i) && i >= 0 && i < monitors.Count && !monitors[i].Primary) perWindow = monitors[i];
            if (perWindow != null && !WindowAudioRouter.EnsureFactory()) perWindow = null; // fallback
            everything = perWindow == null; // laptop-screen copy, sound only, or per-app switching unavailable
        }

        WindowAudioRouter.SetTarget(perWindow);
        AudioRouting.Set(everything);

        Program.Status(sound == "laptop"
            ? "Звук: весь на ноутбуці."
            : everything
                ? "Звук: весь звук ноутбука йде на телефон."
                : "Звук: програми, чиї вікна на другому екрані, звучать на телефоні; решта — на ноутбуці.");
    }
}
