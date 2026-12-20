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
        Console.WriteLine("Віртуальний екран увімкнено ✅");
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
                Console.WriteLine("Віртуальний екран не знайдено — транслюватиму екран ноутбука.\n");
                return;
            }
            Console.WriteLine("Другий екран увімкнено ПРАВОРУЧ від екрана ноутбука — перетягни вікно мишкою за правий край.");
            Console.WriteLine("Коли закриєш це вікно, екран вимкнеться, а всі вікна з нього повернуться на ноутбук.\n");
            ExitHooks.Add(() => DisplayLayout.DetachVirtual());
        }
        catch (Exception ex)
        {
            Console.WriteLine("Не вдалося увімкнути віртуальний екран: " + ex.Message + "\n");
        }
    }
}
