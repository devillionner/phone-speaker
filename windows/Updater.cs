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
        var found = Find();
        if (found == null) return false;
        form.SetState($"Оновлюю PhoneSpeaker до {found.Value.tag}…");
        Log.Write($"Знайдено нову версію {found.Value.tag}, завантажую…");
        return Download(found.Value.url) && Apply(form);
    }

    /// While running: checks for a new version from time to time, downloads it quietly
    /// and restarts into it as soon as no phone is watching.
    public static void StartBackgroundChecks(MainForm form)
    {
        new Thread(() =>
        {
            Thread.Sleep(TimeSpan.FromMinutes(2));
            string? ready = null;
            bool told = false;
            while (true)
            {
                try
                {
                    if (ready == null)
                    {
                        var found = Find();
                        if (found != null && Download(found.Value.url)) ready = found.Value.tag;
                    }
                    if (ready != null)
                    {
                        if (WebServer.Viewers == 0)
                        {
                            Thread.Sleep(TimeSpan.FromSeconds(20)); // make sure the phone really left (not just reloading)
                            if (WebServer.Viewers == 0)
                            {
                                Log.Write($"Встановлюю нову версію {ready}…");
                                if (Apply(form)) return;
                                ready = null;
                            }
                        }
                        else if (!told)
                        {
                            told = true;
                            Log.Write($"Завантажено нову версію {ready} — встановлю, щойно телефон відключиться.");
                        }
                    }
                }
                catch { /* try again later */ }
                Thread.Sleep(ready != null ? TimeSpan.FromSeconds(15) : TimeSpan.FromMinutes(20));
            }
        }) { IsBackground = true }.Start();
    }

    private static (string tag, string url)? Find()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("PhoneSpeaker-Updater");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            var json = http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest").GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(json);
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v'), out var latest)) return null;
            var cur = Current;
            if (new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build)) <=
                new Version(cur.Major, cur.Minor, Math.Max(0, cur.Build))) return null;
            foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
            {
                if (a.GetProperty("name").GetString() == "PhoneSpeaker.exe")
                    return (tag, a.GetProperty("browser_download_url").GetString() ?? "");
            }
        }
        catch { /* offline, rate limit… — just run this version */ }
        return null;
    }

    private static bool Download(string url)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe == null || url.Length == 0) return false;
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
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool Apply(MainForm form)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe == null || !File.Exists(exe + ".new")) return false;
            File.Move(exe, exe + ".old", overwrite: true);
            File.Move(exe + ".new", exe);
            var args = form.IsHiddenInTray ? "--updated --hidden" : "--updated";
            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
            form.CloseFromAnyThread();
            return true;
        }
        catch
        {
            return false;
        }
    }
}
