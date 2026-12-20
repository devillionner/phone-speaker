namespace PhoneSpeaker;

/// The Virtual Display Driver monitor: the driver stays enabled, and PhoneSpeaker attaches the monitor to the
/// desktop while it runs and detaches it on exit (a normal display setting — no admin rights needed),
/// so windows return to the laptop screen automatically.
internal static class VirtualScreen
{
    public static (string id, bool enabled)? FindDevice()
    {
        try
        {
            var output = Setup.Run("powershell.exe",
                "-NoProfile -NonInteractive -Command \"Get-PnpDevice -ErrorAction SilentlyContinue | " +
                "Where-Object { $_.InstanceId -like 'ROOT\\MTTVDD*' -or $_.FriendlyName -like '*Virtual Display*' -or $_.FriendlyName -like '*MttVDD*' } | " +
                "Select-Object -First 1 | ForEach-Object { $_.InstanceId + '|' + $_.Status }\"", 20000).Trim();
            if (string.IsNullOrWhiteSpace(output)) return null;
            var line = output.Split('\n')[0].Trim();
            var parts = line.Split('|');
            bool enabled = parts.Length < 2 || parts[1].Trim().Equals("OK", StringComparison.OrdinalIgnoreCase);
            return (parts[0].Trim(), enabled);
        }
        catch
        {
            return null;
        }
    }

    /// Admin only (setup mode): make sure the driver device is enabled.
    public static void EnableDevice()
    {
        var dev = FindDevice();
        if (dev == null || dev.Value.enabled) return;
        Setup.Run("pnputil.exe", $"/enable-device \"{dev.Value.id}\"", 8000);
        Log.Write("Віртуальний екран увімкнено ✅");
    }

    private const string SettingsFile = @"C:\VirtualDisplayDriver\vdd_settings.xml";
    private const string ResolutionsMarker = "phonespeaker-resolutions-v1";

    /// Phone/tablet-shaped resolutions are registered with the driver (needs admin once).
    public static bool HasPhoneResolutions()
    {
        try { return File.Exists(SettingsFile) && File.ReadAllText(SettingsFile).Contains(ResolutionsMarker); }
        catch { return true; }
    }

    /// Admin only (setup mode): write the driver's settings with resolutions for common phone and tablet shapes.
    public static void EnsurePhoneResolutions()
    {
        if (HasPhoneResolutions()) return;
        var dev = FindDevice();
        if (dev == null) return;
        (int w, int h)[] sizes =
        {
            (1920, 1080), // 16:9
            (2340, 1080), // 19.5:9 — iPhone
            (2400, 1080), // 20:9 — most Android phones
            (2520, 1080), // 21:9
            (2160, 1080), // 18:9
            (2280, 1080), // 19:9
            (2560, 1080), // 21.3:9
            (1728, 1080), // 16:10
            (1920, 1200), // 16:10
            (1620, 1080), // 3:2
            (1440, 1080), // 4:3 — iPad
            (1280, 720),
            (2560, 1440),
        };
        var sb = new System.Text.StringBuilder();
        sb.Append("<?xml version='1.0' encoding='utf-8'?>\n<!-- ").Append(ResolutionsMarker).Append(" -->\n<vdd_settings>\n");
        sb.Append("  <monitors><count>1</count></monitors>\n  <gpu><friendlyname>default</friendlyname></gpu>\n");
        sb.Append("  <global><g_refresh_rate>60</g_refresh_rate></global>\n  <resolutions>\n");
        foreach (var (w, h) in sizes)
            sb.Append($"    <resolution><width>{w}</width><height>{h}</height><refresh_rate>60</refresh_rate></resolution>\n");
        sb.Append("  </resolutions>\n  <options><CustomEdid>false</CustomEdid><PreventSpoof>false</PreventSpoof>" +
                  "<EdidCeaOverride>false</EdidCeaOverride><HardwareCursor>true</HardwareCursor><SDR10bit>false</SDR10bit>" +
                  "<HDRPlus>false</HDRPlus><logging>false</logging><debuglogging>false</debuglogging></options>\n</vdd_settings>\n");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
            File.WriteAllText(SettingsFile, sb.ToString());
            Setup.Run("pnputil.exe", $"/restart-device \"{dev.Value.id}\"", 15000);
            Log.Write("Розміри екрана під телефони й планшети додано ✅");
        }
        catch (Exception ex)
        {
            Log.Write("Не вдалося додати розміри екрана: " + ex.Message);
        }
    }

    public static void StartSession()
    {
        try
        {
            int before = Monitors.GetAll().Count;
            bool onRight = false;
            for (int i = 0; i < 6 && !(onRight = DisplayLayout.AttachVirtualOnRight()); i++) Thread.Sleep(500);
            for (int i = 0; i < 20 && Monitors.GetAll().Count <= before && onRight; i++) Thread.Sleep(150);
            if (!onRight)
            {
                Log.Write("Віртуальний екран не знайдено — транслюватиму екран ноутбука.\n");
                return;
            }
            Log.Write("Другий екран увімкнено ПРАВОРУЧ від екрана ноутбука — перетягни вікно мишкою за правий край.");
            Log.Write("Коли закриєш це вікно, екран вимкнеться, а всі вікна з нього повернуться на ноутбук.\n");
            ExitHooks.Add(() => DisplayLayout.DetachVirtual());
        }
        catch (Exception ex)
        {
            Log.Write("Не вдалося увімкнути віртуальний екран: " + ex.Message + "\n");
        }
    }
}
