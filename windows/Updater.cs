using System.Diagnostics;
using System.Reflection;
using System.Text.Json;

namespace PhoneSpeaker;

/// Checks GitHub releases at start-up and replaces PhoneSpeaker.exe with a newer version.
/// Works when the repository is public; otherwise the check is silently skipped.
internal static class Updater
{
    private const string Repo = "devillionner/phone-speaker";

    private static Version Current => Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 0);
    public static string CurrentVersion => "v" + Current.ToString(3);

    public static void CleanupOld()
    {
        try
        {
            var old = Environment.ProcessPath + ".old";
            if (File.Exists(old)) File.Delete(old);
        }
        catch { /* still in use — next time */ }
    }

    /// Returns true if an update was installed and the new version is starting (this one should exit).
    public static bool TryUpdate(MainForm form)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe == null) return false;
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("PhoneSpeaker-Updater");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            var json = http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest").GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(json);
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v'), out var latest)) return false;
            var cur = Current;
            if (new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build)) <=
                new Version(cur.Major, cur.Minor, Math.Max(0, cur.Build))) return false;

            string? url = null;
            foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
            {
                if (a.GetProperty("name").GetString() == "PhoneSpeaker.exe")
                    url = a.GetProperty("browser_download_url").GetString();
            }
            if (url == null) return false;

            form.SetState($"Оновлюю PhoneSpeaker до {tag}…");
            Log.Write($"Знайдено нову версію {tag}, завантажую…");
            var tmp = exe + ".new";
            using (var dl = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
            {
                dl.DefaultRequestHeaders.UserAgent.ParseAdd("PhoneSpeaker-Updater");
                using var resp = dl.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
                if (!resp.IsSuccessStatusCode) return false;
                using var fs = File.Create(tmp);
                resp.Content.CopyToAsync(fs).GetAwaiter().GetResult();
            }
            if (new FileInfo(tmp).Length < 1_000_000) { File.Delete(tmp); return false; }

            File.Move(exe, exe + ".old", overwrite: true);
            File.Move(tmp, exe);
            Process.Start(new ProcessStartInfo(exe, "--updated") { UseShellExecute = true });
            form.CloseFromAnyThread();
            return true;
        }
        catch
        {
            return false; // offline, private repo, rate limit… — just run this version
        }
    }
}
