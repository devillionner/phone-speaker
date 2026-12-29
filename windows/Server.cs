using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace PhoneSpeaker;

/// Minimal HTTP + WebSocket server: serves the player page and streams audio to it.
internal static class WebServer
{
    private static int viewers;

    /// Number of devices currently connected (audio connections).
    public static int Viewers => Volatile.Read(ref viewers);

    public static void Start(int port)
    {
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        new Thread(() =>
        {
            while (true)
            {
                try
                {
                    var client = listener.AcceptTcpClient();
                    new Thread(() => Handle(client)) { IsBackground = true }.Start();
                }
                catch
                {
                    Thread.Sleep(200);
                }
            }
        }) { IsBackground = true }.Start();
    }

    private static void Handle(TcpClient client)
    {
        try
        {
            client.NoDelay = true;
            var stream = client.GetStream();
            var request = ReadHeaders(stream);
            if (request == null) { client.Dispose(); return; }

            var lines = request.Split("\r\n");
            var parts = lines[0].Split(' ');
            var target = parts.Length > 1 ? parts[1] : "/";
            int qmark = target.IndexOf('?');
            var path = qmark >= 0 ? target[..qmark] : target;
            var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (qmark >= 0)
            {
                foreach (var pair in target[(qmark + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq = pair.IndexOf('=');
                    if (eq > 0) query[pair[..eq]] = Uri.UnescapeDataString(pair[(eq + 1)..]);
                }
            }
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in lines.Skip(1))
            {
                int c = line.IndexOf(':');
                if (c > 0) headers[line[..c].Trim()] = line[(c + 1)..].Trim();
            }

            var remote = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "?";

            // Public, secret-free files for the home-screen shortcut (no key needed).
            if (path == "/apple-touch-icon.png" || path == "/icon.png" || path == "/apple-touch-icon-precomposed.png")
            {
                SendBytes(stream, "200 OK", "image/png", HomeScreen.Icon);
                client.Dispose();
                return;
            }
            if (path == "/manifest.webmanifest")
            {
                SendText(stream, "200 OK", "application/manifest+json; charset=utf-8", HomeScreen.Manifest);
                client.Dispose();
                return;
            }

            if (!Access.Allowed(query))
            {
                // Without the key: only a tiny page that reuses a key saved on this phone, or asks to scan the QR code.
                if (path == "/" && !headers.ContainsKey("Sec-WebSocket-Key"))
                {
                    SendText(stream, "200 OK", "text/html; charset=utf-8", Access.LockedPage);
                }
                else
                {
                    SendText(stream, "403 Forbidden", "text/plain; charset=utf-8", "Forbidden");
                    Program.Status($"Відхилено запит без ключа з {remote}.");
                }
                client.Dispose();
                return;
            }

            bool isWs = headers.TryGetValue("Sec-WebSocket-Key", out var key);
            if (isWs && (path == "/ws" || path == "/video"))
            {
                var accept = Convert.ToBase64String(
                    SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                var resp = "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
                           $"Sec-WebSocket-Accept: {accept}\r\n\r\n";
                var rb = Encoding.ASCII.GetBytes(resp);
                stream.Write(rb, 0, rb.Length);

                QueuedSink sink;
                if (path == "/video")
                {
                    int screen = query.TryGetValue("screen", out var sv) && int.TryParse(sv, out var si) ? si : 0;
                    int width = query.TryGetValue("w", out var wv) && int.TryParse(wv, out var wi) ? wi : 1280;
                    string codec = query.TryGetValue("codec", out var cv) ? cv : "jpeg";
                    sink = new QueuedSink(chunk => WriteFrame(stream, chunk), codec == "h264" ? 8 : 2);
                    var videoSink = sink;
                    new Thread(() => VideoStreamer.Run(videoSink, screen, width, codec, client.Close)) { IsBackground = true }.Start();
                    Program.Status($"Пристрій ({remote}) дивиться екран {screen + 1} ({codec.ToUpperInvariant()}) ✅");
                }
                else
                {
                    sink = new QueuedSink(chunk => WriteFrame(stream, chunk));
                    AudioHub.Add(sink);
                    Interlocked.Increment(ref viewers);
                    Program.Status($"Пристрій ({remote}) підключився ✅");
                }

                // Read (and ignore) anything from the browser until it closes.
                var buf = new byte[1024];
                try
                {
                    while (!sink.IsDead)
                    {
                        int r = stream.Read(buf, 0, buf.Length);
                        if (r <= 0) break;
                        if ((buf[0] & 0x0F) == 0x8) break; // close frame
                    }
                }
                catch { /* ignore */ }
                sink.Kill();
                client.Dispose();
                if (path == "/ws")
                {
                    Interlocked.Decrement(ref viewers);
                    Program.Status($"Пристрій ({remote}) відключився.");
                }
                return;
            }

            byte[] body;
            string status, type;
            if (path == "/" || path == "/index.html")
            {
                body = Encoding.UTF8.GetBytes(PlayerPage.Html);
                status = "200 OK";
                type = "text/html; charset=utf-8";
            }
            else if (path == "/api/state" || path == "/api/mode")
            {
                if (path == "/api/mode")
                    SoundMode.Apply(query.TryGetValue("sound", out var sv) ? sv : SoundMode.Sound,
                                    query.TryGetValue("show", out var shv) ? shv : "auto");
                body = Encoding.UTF8.GetBytes("{\"sound\":\"" + SoundMode.Sound + "\"}");
                status = "200 OK";
                type = "application/json";
            }
            else if (path == "/api/app" || path == "/api/app/toggle")
            {
                if (path == "/api/app/toggle") WindowAudioRouter.ToggleTopApp();
                var st = WindowAudioRouter.TopAppState();
                var json = st == null
                    ? "{\"app\":null}"
                    : "{\"app\":\"" + JsonEscape(st.Value.name) + "\",\"onPhone\":" + (st.Value.onPhone ? "true" : "false") + "}";
                body = Encoding.UTF8.GetBytes(json);
                status = "200 OK";
                type = "application/json";
            }
            else if (path == "/api/fit")
            {
                double a = query.TryGetValue("a", out var av) && double.TryParse(av, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var ad) ? ad : 0;
                var r = DisplayLayout.FitAspect(a);
                if (r != null) Program.Status($"Другий екран підлаштовано під пристрій: {r.Value.w}×{r.Value.h}");
                body = Encoding.UTF8.GetBytes(r == null ? "{\"changed\":false}" : $"{{\"changed\":true,\"w\":{r.Value.w},\"h\":{r.Value.h}}}");
                status = "200 OK";
                type = "application/json";
            }
            else if (path == "/api/caps")
            {
                body = Encoding.UTF8.GetBytes("{\"h264\":" + (Ffmpeg.Ready ? "true" : "false") + "}");
                status = "200 OK";
                type = "application/json";
            }
            else if (path == "/api/input")
            {
                RemoteInput.Handle(query);
                body = Encoding.UTF8.GetBytes("{}");
                status = "200 OK";
                type = "application/json";
            }
            else if (path == "/screens")
            {
                body = Encoding.UTF8.GetBytes(Monitors.Json());
                status = "200 OK";
                type = "application/json";
            }
            else
            {
                body = Encoding.UTF8.GetBytes("Not found");
                status = "404 Not Found";
                type = "text/plain; charset=utf-8";
            }
            var head = $"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\n" +
                       "Cache-Control: no-store\r\nConnection: close\r\n\r\n";
            var hb = Encoding.ASCII.GetBytes(head);
            stream.Write(hb, 0, hb.Length);
            stream.Write(body, 0, body.Length);
            stream.Flush();
            client.Dispose();
        }
        catch
        {
            client.Dispose();
        }
    }

    private static string JsonEscape(string v)
    {
        var sb = new StringBuilder();
        foreach (var ch in v)
        {
            if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
            else if (ch < ' ') sb.Append(' ');
            else sb.Append(ch);
        }
        return sb.ToString();
    }

    private static void SendText(NetworkStream stream, string status, string type, string text) =>
        SendBytes(stream, status, type, Encoding.UTF8.GetBytes(text));

    private static void SendBytes(NetworkStream stream, string status, string type, byte[] body)
    {
        var head = $"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\n" +
                   "Cache-Control: no-store\r\nConnection: close\r\n\r\n";
        var hb = Encoding.ASCII.GetBytes(head);
        stream.Write(hb, 0, hb.Length);
        stream.Write(body, 0, body.Length);
        stream.Flush();
    }

    private static string? ReadHeaders(NetworkStream stream)
    {
        var data = new List<byte>(1024);
        var one = new byte[1];
        while (data.Count < 16384)
        {
            int r = stream.Read(one, 0, 1);
            if (r <= 0) return null;
            data.Add(one[0]);
            int n = data.Count;
            if (n >= 4 && data[n - 4] == '\r' && data[n - 3] == '\n' && data[n - 2] == '\r' && data[n - 1] == '\n')
                return Encoding.ASCII.GetString(data.ToArray(), 0, n - 4);
        }
        return null;
    }

    private static void WriteFrame(NetworkStream stream, byte[] payload)
    {
        int len = payload.Length;
        byte[] frame;
        int offset;
        if (len < 126)
        {
            frame = new byte[2 + len];
            frame[1] = (byte)len;
            offset = 2;
        }
        else if (len < 65536)
        {
            frame = new byte[4 + len];
            frame[1] = 126;
            frame[2] = (byte)(len >> 8);
            frame[3] = (byte)len;
            offset = 4;
        }
        else
        {
            frame = new byte[10 + len];
            frame[1] = 127;
            for (int i = 0; i < 8; i++) frame[2 + i] = (byte)((long)len >> (8 * (7 - i)));
            offset = 10;
        }
        frame[0] = 0x82; // FIN + binary
        Buffer.BlockCopy(payload, 0, frame, offset, len);
        stream.Write(frame, 0, frame.Length);
    }
}

