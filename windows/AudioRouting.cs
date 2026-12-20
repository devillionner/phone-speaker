using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace PhoneSpeaker;

/// "All laptop sound to iPhone" mode: while PhoneSpeaker runs, Windows' default output is VB-CABLE,
/// and the original speakers are restored on exit or when the mode is switched off.
internal static class AudioRouting
{
    private static readonly object gate = new();
    private static bool allSound;

    public static bool AllSound
    {
        get { lock (gate) return allSound; }
    }

    public static void Init()
    {
        ExitHooks.Add(() => { try { RestoreSpeakers(); } catch { } });
        SoundMode.Apply(SoundMode.Sound, "auto");
    }

    /// on = Windows' default output is VB-CABLE (all sound → iPhone); off = normal speakers.
    public static void Set(bool on)
    {
        lock (gate)
        {
            try
            {
                if (on) RouteToCable();
                else RestoreSpeakers();
                allSound = on;
            }
            catch (Exception ex)
            {
                Program.Status("Не вдалося перемкнути звук: " + ex.Message);
            }
        }
    }

    /// If Windows' default output was left on VB-CABLE (e.g. after a crash), put it back on the speakers.
    public static void RecoverSpeakers()
    {
        try { RestoreSpeakers(); } catch { /* ignore */ }
    }

    public static string? CableRenderId()
    {
        try
        {
            using var en = new MMDeviceEnumerator();
            return FindRender(en, isCable: true)?.ID;
        }
        catch
        {
            return null;
        }
    }

    private static void RouteToCable()
    {
        using var en = new MMDeviceEnumerator();
        var cable = FindRender(en, isCable: true);
        if (cable == null)
        {
            Program.Status("Не знайшов «CABLE Input» серед пристроїв виводу.");
            return;
        }
        var current = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        if (current.ID == cable.ID) return;
        if (!IsCable(current)) Settings.Set("speakers", current.ID);
        SetDefault(cable.ID);
        using var check = new MMDeviceEnumerator();
        var now = check.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        Program.Status(now.ID == cable.ID
            ? $"Вивід звуку Windows → {AudioNames.Of(cable)} ✅"
            : $"Windows не дала перемкнути вивід звуку (зараз: {AudioNames.Of(now)}).");
    }

    private static void RestoreSpeakers()
    {
        using var en = new MMDeviceEnumerator();
        var current = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        if (!IsCable(current)) return;

        var savedId = Settings.Get("speakers", "");
        var target = en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
                       .FirstOrDefault(d => d.ID == savedId)
                     ?? FindRender(en, isCable: false);
        if (target != null) SetDefault(target.ID);
    }

    private static MMDevice? FindRender(MMDeviceEnumerator en, bool isCable)
    {
        List<MMDevice> all;
        try { all = en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).ToList(); }
        catch { return null; }
        if (!isCable) return all.FirstOrDefault(d => !IsCable(d));
        // Prefer the plain "CABLE Input" over "CABLE In 16ch".
        return all.FirstOrDefault(d => AudioNames.Of(d).StartsWith("CABLE Input", StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(d => IsCable(d) && !AudioNames.Of(d).Replace(" ", "").Contains("16ch", StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(IsCable);
    }

    private static bool IsCable(MMDevice d) =>
        AudioNames.Of(d).Contains("CABLE Input", StringComparison.OrdinalIgnoreCase) ||
        AudioNames.Of(d).Contains("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase);

    private static void SetDefault(string deviceId)
    {
        var policy = (IPolicyConfig)new PolicyConfigClient();
        try
        {
            for (int role = 0; role < 3; role++)
            {
                int hr = policy.SetDefaultEndpoint(deviceId, role);
                if (hr != 0) Program.Status($"SetDefaultEndpoint помилка 0x{hr:X8} (role {role})");
            }
        }
        finally
        {
            Marshal.ReleaseComObject(policy);
        }
    }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(IntPtr a, IntPtr b);
        [PreserveSig] int GetDeviceFormat(IntPtr a, int b, IntPtr c);
        [PreserveSig] int ResetDeviceFormat(IntPtr a);
        [PreserveSig] int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetProcessingPeriod(IntPtr a, IntPtr b);
        [PreserveSig] int GetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int SetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int GetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int visible);
    }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class PolicyConfigClient
    {
    }
}

/// Reading a device's name can fail for a broken/half-removed device — such devices are simply skipped.
internal static class AudioNames
{
    public static string Of(MMDevice d)
    {
        try { return d.FriendlyName ?? ""; }
        catch { return ""; }
    }
}

/// Tiny key=value settings file in %APPDATA%\PhoneSpeaker.
internal static class Settings
{
    private static readonly object gate = new();
    private static readonly string FilePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhoneSpeaker", "settings.txt");

    public static string Get(string key, string fallback)
    {
        lock (gate) return Load().TryGetValue(key, out var v) ? v : fallback;
    }

    public static void Set(string key, string value)
    {
        lock (gate)
        {
            var all = Load();
            all[key] = value;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllLines(FilePath, all.Select(kv => kv.Key + "=" + kv.Value));
            }
            catch { /* ignore */ }
        }
    }

    private static Dictionary<string, string> Load()
    {
        var d = new Dictionary<string, string>();
        try
        {
            if (!File.Exists(FilePath)) return d;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                int i = line.IndexOf('=');
                if (i > 0) d[line[..i]] = line[(i + 1)..];
            }
        }
        catch { /* ignore */ }
        return d;
    }
}

/// Runs cleanup actions once when PhoneSpeaker closes (window closed, "Exit", or the process ends).
internal static class ExitHooks
{
    private static readonly List<Action> actions = new();
    private static int ran;

    public static void Install()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => RunAll();
    }

    public static void Add(Action a)
    {
        lock (actions) actions.Add(a);
    }

    public static void RunAll()
    {
        if (Interlocked.Exchange(ref ran, 1) == 1) return;
        Action[] copy;
        lock (actions) copy = actions.ToArray();
        // Audio/COM objects were created on MTA threads — clean up on one too.
        var t = new Thread(() =>
        {
            foreach (var a in copy)
            {
                try { a(); } catch { /* best effort */ }
            }
        });
        t.SetApartmentState(ApartmentState.MTA);
        t.Start();
        t.Join(10000);
    }
}
