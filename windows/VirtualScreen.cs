namespace PhoneSpeaker;

/// Turns the Virtual Display Driver monitor on while PhoneSpeaker runs and off when it closes,
/// so windows return to the laptop screen automatically.
internal static class VirtualScreen
{
    private static string? instanceId;

    public static void EnableForSession()
    {
        try
        {
            instanceId = FindInstanceId();
            if (instanceId == null) return;

            int before = Monitors.GetAll().Count;
            Setup.Run("pnputil.exe", $"/enable-device \"{instanceId}\"", 8000);

            // Give Windows a moment to add the monitor.
            for (int i = 0; i < 30 && Monitors.GetAll().Count <= before; i++) Thread.Sleep(200);
            bool onRight = false;
            for (int i = 0; i < 5 && !(onRight = DisplayLayout.PlaceVirtualOnRight()); i++) Thread.Sleep(500);
            Console.WriteLine("Віртуальний екран увімкнено. Він вимкнеться, коли закриєш це вікно,");
            Console.WriteLine("і всі вікна з нього повернуться на екран ноутбука.");
            Console.WriteLine(onRight
                ? "Він стоїть ПРАВОРУЧ від екрана ноутбука — просто перетягни вікно мишкою за правий край.\n"
                : "Щоб перенести вікно на віртуальний екран — Win + Shift + →.\n");

            ExitHooks.Add(() => Setup.Run("pnputil.exe", $"/disable-device \"{instanceId}\"", 4000));
        }
        catch (Exception ex)
        {
            Console.WriteLine("Не вдалося керувати віртуальним екраном: " + ex.Message + "\n");
        }
    }

    public static string? FindInstanceId()
    {
        try
        {
            var output = Setup.Run("powershell.exe",
                "-NoProfile -NonInteractive -Command \"(Get-PnpDevice -ErrorAction SilentlyContinue | " +
                "Where-Object { $_.InstanceId -like 'ROOT\\MTTVDD*' -or $_.FriendlyName -like '*Virtual Display*' -or $_.FriendlyName -like '*MttVDD*' } | " +
                "Select-Object -First 1).InstanceId\"", 20000).Trim();
            return string.IsNullOrWhiteSpace(output) ? null : output.Split('\n')[0].Trim();
        }
        catch
        {
            return null;
        }
    }
}
