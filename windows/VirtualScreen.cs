using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PhoneSpeaker;

/// Turns the Virtual Display Driver monitor on while PhoneSpeaker runs and off when it closes,
/// so windows return to the laptop screen automatically.
internal static class VirtualScreen
{
    private delegate bool ConsoleCtrlHandler(int ctrlType);

    [DllImport("kernel32.dll")]
    private static extern bool SetConsoleCtrlHandler(ConsoleCtrlHandler handler, bool add);

    private static ConsoleCtrlHandler? handler; // keep a reference so it isn't garbage-collected
    private static string? instanceId;
    private static int disabled;

    public static void EnableForSession()
    {
        try
        {
            instanceId = FindInstanceId();
            if (instanceId == null)
            {
                Console.WriteLine("Віртуальний екран (Virtual Display Driver) не знайдено — транслюватиму звичайний екран.\n");
                return;
            }

            int before = Monitors.GetAll().Count;
            RunPnpUtil("/enable-device");

            // Give Windows a moment to add the monitor.
            for (int i = 0; i < 30 && Monitors.GetAll().Count <= before; i++) Thread.Sleep(200);
            Console.WriteLine("Віртуальний екран увімкнено. Він вимкнеться, коли закриєш це вікно,");
            Console.WriteLine("і всі вікна з нього повернуться на екран ноутбука.\n");

            handler = _ => { Disable(); return false; };
            SetConsoleCtrlHandler(handler, true);
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Disable();
        }
        catch (Exception ex)
        {
            Console.WriteLine("Не вдалося керувати віртуальним екраном: " + ex.Message + "\n");
        }
    }

    private static void Disable()
    {
        if (instanceId == null || Interlocked.Exchange(ref disabled, 1) == 1) return;
        try { RunPnpUtil("/disable-device"); } catch { /* best effort */ }
    }

    private static string? FindInstanceId()
    {
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -NonInteractive -Command \"(Get-PnpDevice -Class Display -ErrorAction SilentlyContinue | " +
                        "Where-Object { $_.FriendlyName -like '*Virtual Display*' } | Select-Object -First 1).InstanceId\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd().Trim();
        p.WaitForExit(15000);
        return string.IsNullOrWhiteSpace(output) ? null : output.Split('\n')[0].Trim();
    }

    private static void RunPnpUtil(string action)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "pnputil.exe",
            Arguments = $"{action} \"{instanceId}\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit(4000);
    }
}
