using System.Diagnostics;
using System.IO.Compression;

namespace PhoneSpeaker;

/// Downloads ffmpeg once (to %LOCALAPPDATA%\PhoneSpeaker) and picks the best H.264 encoder for this PC.
internal static class Ffmpeg
{
    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhoneSpeaker");
    public static readonly string ExePath = Path.Combine(Dir, "ffmpeg.exe");

    private static readonly string[] Urls =
    {
        "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip",
        "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip",
    };

    private static volatile string? encoder;
    public static bool Ready => encoder != null;
    public static string? Encoder => encoder;

    public static void PrepareInBackground()
    {
        var t = new Thread(Prepare) { IsBackground = true };
        t.Start();
    }

    private static void Prepare()
    {
        try
        {
            if (!File.Exists(ExePath) || !Works())
            {
                Log.Write("Завантажую кодек відео H.264 (один раз, ~100 МБ)… Поки що картинка йде у звичайній якості.");
                if (!Download())
                {
                    Log.Write("Не вдалося завантажити кодек — картинка йтиме у звичайній якості (JPEG).");
                    return;
                }
            }
            var saved = Settings.Get("encoder", "");
            var candidates = new[] { "h264_qsv", "h264_nvenc", "h264_amf", "libx264" };
            if (saved.Length > 0 && candidates.Contains(saved) && TestEncoder(saved))
            {
                encoder = saved;
            }
            else
            {
                foreach (var c in candidates)
                {
                    if (!TestEncoder(c)) continue;
                    encoder = c;
                    Settings.Set("encoder", c);
                    break;
                }
            }
            Log.Write(encoder == null
                ? "Жоден кодер H.264 не запрацював — картинка йтиме у звичайній якості (JPEG)."
                : $"Відео H.264 готове ✅ ({(encoder == "libx264" ? "процесор" : "відеокарта")}: {encoder}). Онови сторінку на телефоні.");
        }
        catch (Exception ex)
        {
            Log.Write("Кодек відео недоступний: " + ex.Message);
        }
    }

    private static bool Works()
    {
        try
        {
            return Setup.Run(ExePath, "-hide_banner -version", 15000).Contains("ffmpeg version");
        }
        catch
        {
            return false;
        }
    }

    private static bool Download()
    {
        Directory.CreateDirectory(Dir);
        var zip = Path.Combine(Dir, "ffmpeg-download.zip");
        foreach (var url in Urls)
        {
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("PhoneSpeaker/1.0");
                    using var resp = http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
                    if (!resp.IsSuccessStatusCode) continue;
                    using var fs = File.Create(zip);
                    resp.Content.CopyToAsync(fs).GetAwaiter().GetResult();
                }
                using (var archive = ZipFile.OpenRead(zip))
                {
                    var entry = archive.Entries.FirstOrDefault(e =>
                        e.FullName.EndsWith("bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase));
                    if (entry == null) continue;
                    entry.ExtractToFile(ExePath, overwrite: true);
                }
                if (Works()) return true;
            }
            catch
            {
                // try the next mirror
            }
            finally
            {
                try { File.Delete(zip); } catch { /* ignore */ }
            }
        }
        return false;
    }

    private static bool TestEncoder(string enc)
    {
        try
        {
            var psi = new ProcessStartInfo(ExePath,
                $"-hide_banner -loglevel error -f lavfi -i color=c=black:s=640x360:r=30 -frames:v 15 " +
                $"{EncoderArgs(enc, 1280)} -f null -")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };
            using var p = Process.Start(psi)!;
            p.StandardOutput.ReadToEndAsync();
            p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(20000))
            {
                try { p.Kill(); } catch { /* ignore */ }
                return false;
            }
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    /// Low-latency encoder settings: no B-frames, a keyframe every second, bitrate by picture width.
    public static string EncoderArgs(string enc, int width)
    {
        int kbps = width > 1280 ? 8000 : 5000;
        string rate = $"-b:v {kbps}k -maxrate {kbps * 3 / 2}k -bufsize {kbps / 2}k -g 30 -bf 0";
        return enc switch
        {
            "h264_qsv" => $"-vf format=nv12 -c:v h264_qsv -preset veryfast -look_ahead 0 -async_depth 1 -profile:v main {rate}",
            "h264_nvenc" => $"-pix_fmt yuv420p -c:v h264_nvenc -preset p1 -tune ull -zerolatency 1 -profile:v main {rate}",
            "h264_amf" => $"-vf format=nv12 -c:v h264_amf -usage ultralowlatency -quality speed -profile:v main {rate}",
            _ => $"-pix_fmt yuv420p -c:v libx264 -preset ultrafast -tune zerolatency -profile:v main -x264-params repeat-headers=1 {rate}",
        };
    }
}

/// Splits an H.264 Annex-B byte stream into access units (one per frame), using access unit delimiters.
internal sealed class AnnexBSplitter
{
    private readonly MemoryStream buf = new();
    private byte[]? sps, pps;

    /// Feeds bytes; calls onFrame(au, isKey) for every complete frame. SPS/PPS are added to keyframes if missing.
    public void Push(byte[] data, int count, Action<byte[], bool> onFrame)
    {
        buf.Write(data, 0, count);
        var b = buf.GetBuffer();
        int len = (int)buf.Length;

        // positions of access unit delimiters (NAL type 9)
        var auds = new List<int>();
        for (int i = 0; i + 3 < len; i++)
        {
            if (b[i] == 0 && b[i + 1] == 0 && b[i + 2] == 1 && (b[i + 3] & 0x1F) == 9)
            {
                int start = (i > 0 && b[i - 1] == 0) ? i - 1 : i;
                auds.Add(start);
            }
        }
        if (auds.Count < 2) return;

        for (int k = 0; k + 1 < auds.Count; k++)
        {
            int s = auds[k], e = auds[k + 1];
            var au = new byte[e - s];
            Buffer.BlockCopy(b, s, au, 0, au.Length);
            Emit(au, onFrame);
        }

        int keep = len - auds[^1];
        var rest = new byte[keep];
        Buffer.BlockCopy(b, auds[^1], rest, 0, keep);
        buf.SetLength(0);
        buf.Write(rest, 0, keep);
    }

    private void Emit(byte[] au, Action<byte[], bool> onFrame)
    {
        bool key = false, hasSps = false, hasPps = false;
        foreach (var (start, length) in Nals(au))
        {
            int type = au[start] & 0x1F;
            if (type == 5) key = true;
            else if (type == 7) { hasSps = true; sps = au.AsSpan(start, length).ToArray(); }
            else if (type == 8) { hasPps = true; pps = au.AsSpan(start, length).ToArray(); }
        }
        if (key && (!hasSps || !hasPps) && sps != null && pps != null)
        {
            var ms = new MemoryStream();
            byte[] sc = { 0, 0, 0, 1 };
            if (!hasSps) { ms.Write(sc); ms.Write(sps); }
            if (!hasPps) { ms.Write(sc); ms.Write(pps); }
            ms.Write(au);
            au = ms.ToArray();
        }
        onFrame(au, key);
    }

    /// (offset, length) of each NAL payload (after its start code).
    private static IEnumerable<(int, int)> Nals(byte[] a)
    {
        var starts = new List<int>();
        for (int i = 0; i + 2 < a.Length; i++)
        {
            if (a[i] == 0 && a[i + 1] == 0 && a[i + 2] == 1)
            {
                starts.Add(i + 3);
                i += 2;
            }
        }
        for (int k = 0; k < starts.Count; k++)
        {
            int end = k + 1 < starts.Count ? starts[k + 1] - 3 : a.Length;
            while (end > starts[k] && a[end - 1] == 0) end--; // trailing zero of a 4-byte start code
            if (end > starts[k]) yield return (starts[k], end - starts[k]);
        }
    }
}
