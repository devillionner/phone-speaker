using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Principal;
using Microsoft.Win32;
using NAudio.CoreAudioApi;

namespace PhoneSpeaker;

/// First-run setup: installs whatever is missing (VB-CABLE, Virtual Display Driver, firewall rule).
internal static class Setup
{
    private static readonly string TempDir = Path.Combine(Path.GetTempPath(), "PhoneSpeakerSetup");

    private static readonly string[] VbCableUrls =
    {
        "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack45.zip",
        "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack43.zip",
    };

    private const string VcRedistUrl = "https://aka.ms/vs/17/release/vc_redist.x64.exe";

    public const int WebPort = 8777;

    public static bool IsAdmin()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// What still has to be installed or switched on (needs admin rights). Empty = all good.
    public static List<string> Check()
    {
        var missing = new List<string>();
        if (!HasCable()) missing.Add("VB-CABLE");
        var vdd = VirtualScreen.FindDevice();
        if (vdd == null) missing.Add("віртуальний екран");
        else if (!vdd.Value.enabled) missing.Add("увімкнути віртуальний екран");
        if (!FirewallOk()) missing.Add("дозвіл у брандмауері");
        return missing;
    }

    /// Runs this exe again with "--setup" as administrator (one UAC prompt) and waits for it.
    public static void RunWithAdminRights()
    {
        if (IsAdmin())
        {
            RunSetupMode();
            return;
        }
        Console.WriteLine("Зараз Windows спитає дозвіл — натисни «Так». Налаштування відкриється в окремому вікні.");
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--setup")
            {
                UseShellExecute = true,
                Verb = "runas",
            });
            p?.WaitForExit();
        }
        catch (Win32Exception)
        {
            Console.WriteLine("Без дозволу адміністратора не можу нічого встановити.");
        }
    }

    /// The elevated part: install/enable whatever is missing, then exit.
    public static int RunSetupMode()
    {
        Console.Title = "PhoneSpeaker — налаштування";
        Console.WriteLine("PhoneSpeaker — налаштування (один раз)\n");
        EnsureFirewall();
        bool cable = EnsureVbCable();
        EnsureVirtualDisplay();
        VirtualScreen.EnableDevice();
        MaybeMakeNetworkPrivate();
        if (!cable)
        {
            Console.WriteLine("\nНатисни Enter, щоб закрити це вікно.");
            Console.ReadLine();
            return 2;
        }
        Console.WriteLine("\nГотово ✅ Це вікно закриється само.");
        Thread.Sleep(2500);
        return 0;
    }

    public static void EnsureFirewall()
    {
        if (FirewallOk()) return;
        try
        {
            var exe = Environment.ProcessPath ?? "";
            if (exe.Length == 0) return;
            Run("netsh.exe", "advfirewall firewall delete rule name=\"PhoneSpeaker\"", 10000);
            Run("netsh.exe", "advfirewall firewall add rule name=\"PhoneSpeaker\" dir=in action=allow " +
                             $"program=\"{exe}\" protocol=TCP localport={WebPort} profile=private enable=yes", 10000);
            Console.WriteLine("Дозвіл у брандмауері додано (тільки приватні мережі) ✅");
        }
        catch
        {
            // not critical
        }
    }

    /// The rule exists for this exe and this port (works without admin rights).
    private static bool FirewallOk()
    {
        try
        {
            var exe = Environment.ProcessPath ?? "";
            var o = Run("netsh.exe", "advfirewall firewall show rule name=\"PhoneSpeaker\" verbose", 10000);
            return exe.Length > 0 && o.Contains(exe, StringComparison.OrdinalIgnoreCase) && o.Contains(WebPort.ToString());
        }
        catch
        {
            return true; // can't tell — don't nag
        }
    }

    private static List<string> PublicNetworks()
    {
        try
        {
            var o = Run("powershell.exe",
                "-NoProfile -NonInteractive -Command \"Get-NetConnectionProfile | Where-Object { $_.NetworkCategory -eq 'Public' } | ForEach-Object { $_.Name }\"",
                15000);
            return o.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        }
        catch
        {
            return new List<string>();
        }
    }

    public static void WarnIfPublicNetwork()
    {
        var pub = PublicNetworks();
        if (pub.Count == 0) return;
        Console.WriteLine($"⚠ Мережа «{string.Join("», «", pub)}» позначена в Windows як публічна — айфон до неї не підключиться.");
        Console.WriteLine("  Якщо це твоя домашня мережа: Налаштування → Мережа та Інтернет → Wi‑Fi → властивості мережі → «Приватна мережа».\n");
    }

    private static void MaybeMakeNetworkPrivate()
    {
        var pub = PublicNetworks();
        if (pub.Count == 0) return;
        foreach (var name in pub)
        {
            if (Settings.Get("askedpublic", "") == name) continue;
            Console.WriteLine($"\nМережа «{name}» позначена як публічна, тому айфон не зможе підключитися.");
            Console.Write("Це твоя домашня (довірена) мережа? Зробити її приватною? [т/н]: ");
            var ans = (Console.ReadLine() ?? "").Trim().ToLowerInvariant();
            Settings.Set("askedpublic", name);
            if (ans.StartsWith("т") || ans.StartsWith("y") || ans.StartsWith("д"))
            {
                var safe = name.Replace("'", "''");
                Run("powershell.exe", $"-NoProfile -NonInteractive -Command \"Set-NetConnectionProfile -Name '{safe}' -NetworkCategory Private\"", 15000);
                Console.WriteLine("Мережу зроблено приватною ✅");
            }
        }
    }

    public static bool HasCable() => FindCapture("CABLE Output") != null;

    public static MMDevice? FindCapture(string name)
    {
        using var en = new MMDeviceEnumerator();
        return en.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
                 .FirstOrDefault(d => d.FriendlyName.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    /// Returns false if VB-CABLE is still missing (e.g. a reboot is needed).
    public static bool EnsureVbCable()
    {
        if (HasCable()) return true;

        Console.WriteLine("Встановлюю VB-CABLE (віртуальний аудіокабель)…");
        Console.WriteLine("Якщо Windows спитає про встановлення драйвера — натисни «Встановити».");
        try
        {
            Directory.CreateDirectory(TempDir);
            var zip = Path.Combine(TempDir, "vbcable.zip");
            var dir = Path.Combine(TempDir, "vbcable");
            if (!VbCableUrls.Any(u => TryDownload(u, zip)))
            {
                Console.WriteLine("Не вдалося завантажити VB-CABLE. Перевір інтернет або встанови вручну: https://vb-audio.com/Cable/");
                return false;
            }
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            ZipFile.ExtractToDirectory(zip, dir);
            var setup = Directory.GetFiles(dir, "VBCABLE_Setup_x64.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (setup == null)
            {
                Console.WriteLine("В архіві VB-CABLE не знайдено інсталятор.");
                return false;
            }
            Run(setup, "-i -h", 180000);
        }
        catch (Exception ex)
        {
            Console.WriteLine("Помилка встановлення VB-CABLE: " + ex.Message);
            return false;
        }

        for (int i = 0; i < 40; i++)
        {
            if (HasCable())
            {
                Console.WriteLine("VB-CABLE встановлено ✅\n");
                return true;
            }
            Thread.Sleep(500);
        }
        Console.WriteLine("VB-CABLE встановлено, але Windows ще не бачить його.");
        Console.WriteLine("Перезавантаж ноутбук і запусти PhoneSpeaker знову.");
        return false;
    }

    public static void EnsureVirtualDisplay()
    {
        if (VirtualScreen.FindDevice() != null) return;

        Console.WriteLine("Встановлюю віртуальний екран (Virtual Display Driver)…");
        try
        {
            EnsureVcRedist();
            Directory.CreateDirectory(TempDir);
            var script = Path.Combine(TempDir, "vdd-install.ps1");
            File.WriteAllText(script, VddInstallScript);
            Run("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"", 300000);
        }
        catch (Exception ex)
        {
            Console.WriteLine("Помилка встановлення віртуального екрана: " + ex.Message);
        }

        Console.WriteLine(VirtualScreen.FindDevice() != null
            ? "Віртуальний екран встановлено ✅\n"
            : "Віртуальний екран не встановився — транслюватиму основний екран.\n");
    }

    private static void EnsureVcRedist()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64");
            if (key?.GetValue("Installed") is int installed && installed == 1) return;
        }
        catch { /* fall through and install */ }

        var exe = Path.Combine(TempDir, "vc_redist.x64.exe");
        if (TryDownload(VcRedistUrl, exe))
            Run(exe, "/install /quiet /norestart", 300000);
    }

    private static bool TryDownload(string url, string path)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) PhoneSpeaker/1.0");
            using var resp = http.GetAsync(url).GetAwaiter().GetResult();
            if (!resp.IsSuccessStatusCode) return false;
            using var fs = File.Create(path);
            resp.Content.CopyToAsync(fs).GetAwaiter().GetResult();
            return new FileInfo(path).Length > 1000;
        }
        catch
        {
            return false;
        }
    }

    public static string Run(string file, string args, int timeoutMs)
    {
        var psi = new ProcessStartInfo
        {
            FileName = file,
            Arguments = args,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var p = Process.Start(psi)!;
        var outTask = p.StandardOutput.ReadToEndAsync();
        p.StandardError.ReadToEndAsync();
        p.WaitForExit(timeoutMs);
        return outTask.IsCompleted ? outTask.Result : "";
    }

    // Based on the Virtual Display Driver project's "Community Scripts/silent-install.ps1".
    private const string VddInstallScript = """
$ErrorActionPreference = 'Stop'
$NefConURL = "https://github.com/nefarius/nefcon/releases/download/v1.14.0/nefcon_v1.14.0.zip"
$DriverURL = "https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/25.7.23/VirtualDisplayDriver-x86.Driver.Only.zip"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$tempDir = Join-Path $env:TEMP "VDDInstall"
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
$nefZip = Join-Path $tempDir "nefcon.zip"
Invoke-WebRequest -Uri $NefConURL -OutFile $nefZip -UseBasicParsing
Expand-Archive -Path $nefZip -DestinationPath $tempDir -Force
$nefExe = Join-Path $tempDir "x64\nefconw.exe"
$drvZip = Join-Path $tempDir "driver.zip"
Invoke-WebRequest -Uri $DriverURL -OutFile $drvZip -UseBasicParsing
Expand-Archive -Path $drvZip -DestinationPath $tempDir -Force
$catFile = Join-Path $tempDir 'VirtualDisplayDriver\mttvdd.cat'
$certs = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2Collection
$certs.Import([System.IO.File]::ReadAllBytes($catFile))
$certDir = Join-Path $tempDir "ExportedCerts"
New-Item -ItemType Directory -Path $certDir -Force | Out-Null
foreach ($c in $certs) {
  $p = Join-Path $certDir "$($c.Thumbprint).cer"
  [System.IO.File]::WriteAllBytes($p, $c.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Cert))
  Import-Certificate -FilePath $p -CertStoreLocation "Cert:\LocalMachine\TrustedPublisher" | Out-Null
}
Push-Location $tempDir
& $nefExe install .\VirtualDisplayDriver\MttVDD.inf "Root\MttVDD"
Start-Sleep -Seconds 10
Pop-Location
Remove-Item -Path $tempDir -Recurse -Force -ErrorAction SilentlyContinue
""";
}
