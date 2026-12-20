using System.Diagnostics;
using System.Drawing;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Forms;
using QRCoder;

namespace PhoneSpeaker;

internal static class Program
{
    public const int WebPort = 8777;
    public const int OutRate = 48000;
    private const string MutexName = "PhoneSpeaker.SingleInstance";

    public static void Status(string text) => Log.Status(text);

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--watchdog")
        {
            Watchdog.Run(int.TryParse(args[1], out var pid) ? pid : 0);
            return 0;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        ExitHooks.Install();

        if (args.Contains("--setup")) return TaskForm.Run("PhoneSpeaker — налаштування", Setup.RunSetupSteps);
        if (args.Contains("--uninstall")) return TaskForm.Run("PhoneSpeaker — видалення", Setup.RunUninstallSteps);

        Updater.CleanupOld();
        using var mutex = new Mutex(false, MutexName);
        bool owned;
        try
        {
            owned = mutex.WaitOne(args.Contains("--updated") ? 20000 : 0);
        }
        catch (AbandonedMutexException)
        {
            owned = true;
        }
        if (!owned)
        {
            MessageBox.Show("PhoneSpeaker вже запущено — його значок у треї біля годинника.", "PhoneSpeaker",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        var form = new MainForm();
        form.InfoProvider = () =>
        {
            int n = WebServer.Viewers;
            string devices = n == 0 ? "Пристроїв не підключено" : $"Підключено пристроїв: {n}";
            string video = Ffmpeg.Ready ? $"відео H.264 ({Ffmpeg.Encoder})" : "відео JPEG";
            return devices + "  ·  " + video;
        };
        Log.Attach(form.AppendLog);
        form.UninstallRequested += () => Uninstall(form);
        form.Shown += (_, _) =>
        {
            if (args.Contains("--hidden")) form.BeginInvoke(form.HideToTray); // was in the tray before an update
            var t = new Thread(() => Startup(form)) { IsBackground = true };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        };
        Application.Run(form);
        try { mutex.ReleaseMutex(); } catch { /* ignore */ }
        return 0;
    }

    private static void Startup(MainForm form)
    {
        try
        {
            Log.Write($"PhoneSpeaker {Updater.CurrentVersion}");
            form.SetState("Перевіряю оновлення…");
            if (Updater.TryUpdate(form)) return;

            form.SetState("Перевіряю, чи все встановлено…");
            var missing = Setup.Check();
            if (missing.Count > 0)
            {
                Log.Write("Потрібно налаштувати: " + string.Join(", ", missing) + ".");
                form.SetState("Налаштовую… Якщо Windows спитає дозвіл — натисни «Так».");
                Setup.RunElevated("--setup");
            }

            var device = Setup.FindCapture("CABLE Output");
            if (device == null)
            {
                form.SetState("❌ Немає VB-CABLE. Якщо його щойно встановлено — перезавантаж ноутбук і запусти PhoneSpeaker знову.");
                Log.Write("VB-CABLE не знайдено.");
                return;
            }

            Watchdog.Start();
            AudioRouting.RecoverSpeakers();
            VirtualScreen.StartSession();
            AudioRouting.Init();
            Capture.Start(device);
            WebServer.Start(WebPort);
            Ffmpeg.PrepareInBackground();
            Updater.StartBackgroundChecks(form);

            var ips = LocalAddresses();
            if (ips.Count == 0)
            {
                form.SetState("❌ Ноутбук не підключений до Wi‑Fi. Підключись і запусти PhoneSpeaker знову.");
                return;
            }
            var url = $"http://{ips[0]}:{WebPort}/?k={Access.Token}";
            using var gen = new QRCodeGenerator();
            using var data = gen.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
            var png = new PngByteQRCode(data).GetGraphic(10);
            var image = Image.FromStream(new MemoryStream(png));
            form.SetQr(url, image);
            form.SetState("✅ Готово — відскануй QR-код камерою телефона.\nЗакриєш PhoneSpeaker — вікна й звук повернуться на ноутбук.");
            Log.Write("Посилання містить секретний ключ — не пересилай його стороннім.");
        }
        catch (Exception ex)
        {
            form.SetState("❌ Помилка запуску: " + ex.Message);
            Log.Write("Помилка запуску: " + ex);
        }
    }

    private static void Uninstall(MainForm form)
    {
        var ok = MessageBox.Show(form,
            "Видалити з ноутбука все, що встановив PhoneSpeaker?\n\n" +
            "• драйвер VB-CABLE\n• драйвер віртуального екрана\n• правило брандмауера, налаштування й кодек відео\n\n" +
            "Сам файл PhoneSpeaker.exe потім просто видали. Після видалення варто перезавантажити ноутбук.",
            "PhoneSpeaker", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (ok != DialogResult.Yes) return;
        ExitHooks.RunAll();
        Setup.RunElevated("--uninstall");
        form.Close();
    }

    public static List<string> LocalAddresses()
    {
        var result = new List<(int rank, string ip)>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up) continue;
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var name = (ni.Name + " " + ni.Description).ToLowerInvariant();
            if (name.Contains("virtual") || name.Contains("vmware") || name.Contains("hyper-v") || name.Contains("vethernet"))
                continue;
            int rank = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 0 : 1;
            foreach (var ua in ni.GetIPProperties().UnicastAddresses)
            {
                if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                var s = ua.Address.ToString();
                if (s.StartsWith("169.254.") || s.StartsWith("127.")) continue;
                result.Add((rank, s));
            }
        }
        return result.OrderBy(r => r.rank).Select(r => r.ip).Distinct().ToList();
    }
}

/// A second, invisible copy of PhoneSpeaker that waits for the main one to exit.
/// If it was killed (Task Manager, crash), it puts sound and screens back the way they were.
internal static class Watchdog
{
    public static void Start()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--watchdog {Environment.ProcessId}")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });
        }
        catch
        {
            // not critical
        }
    }

    public static void Run(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            p.WaitForExit();
        }
        catch
        {
            // already gone
        }
        Thread.Sleep(1500);
        // An updated copy may already be running — then it owns the setup, leave everything as is.
        if (Mutex.TryOpenExisting("PhoneSpeaker.SingleInstance", out var m))
        {
            m.Dispose();
            return;
        }
        var t = new Thread(() =>
        {
            try { AudioRouting.RecoverSpeakers(); } catch { /* ignore */ }
            try { WindowAudioRouter.RecoverLeftovers(); } catch { /* ignore */ }
            try { DisplayLayout.DetachVirtual(); } catch { /* ignore */ }
        });
        t.SetApartmentState(ApartmentState.MTA);
        t.Start();
        t.Join(20000);
    }
}
