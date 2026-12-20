using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using QRCoder;

namespace PhoneSpeaker;

internal static class Program
{
    private const int IphoneAppPort = 7777; // native iOS app over USB (optional)
    private const int WebPort = 8777;       // Safari page over Wi-Fi
    public const int OutRate = 48000;

    private static readonly object logGate = new();
    private static string lastStatus = "";

    private static void Main()
    {
        Monitors.MakeDpiAware();
        Console.OutputEncoding = Encoding.UTF8;
        Console.Title = "PhoneSpeaker — екран і звук на айфон";
        Console.WriteLine("PhoneSpeaker — екран і звук з ноутбука на айфон");
        Console.WriteLine("Щоб вийти, просто закрий це вікно.\n");

        ExitHooks.Install();
        Console.WriteLine("Перевіряю, чи все встановлено…\n");
        Setup.EnsureFirewall();
        if (!Setup.EnsureVbCable())
        {
            Console.WriteLine("\nНатисни Enter, щоб вийти.");
            Console.ReadLine();
            return;
        }
        Setup.EnsureVirtualDisplay();

        var device = PickDevice();
        if (device == null)
        {
            Console.WriteLine("\nНатисни Enter, щоб вийти.");
            Console.ReadLine();
            return;
        }

        VirtualScreen.EnableForSession();
        AudioRouting.Init();
        Capture.Start(device);
        WebServer.Start(WebPort);
        PrintWebAddress();
        Console.WriteLine("Звук вікон, які ти перетягнеш на другий екран, гратиме на айфоні (змінити — ⚙ на айфоні).");
        Console.WriteLine("Закриєш вікно — звук і всі вікна повернуться на ноутбук.\n");

        // Native iOS app over the USB cable (works only if the app is installed).
        new Thread(UsbLoop) { IsBackground = true }.Start();

        Thread.Sleep(Timeout.Infinite);
    }

    private static void PrintWebAddress()
    {
        var ips = LocalAddresses();
        if (ips.Count == 0)
        {
            Console.WriteLine("Не знайшов Wi‑Fi мережу на ноутбуці. Підключись до Wi‑Fi і перезапусти програму.\n");
            return;
        }

        var url = $"http://{ips[0]}:{WebPort}";
        Console.WriteLine("════════════════════════════════════════════");
        Console.WriteLine(" На айфоні (та сама Wi‑Fi мережа) відкрий у Safari:");
        Console.WriteLine($"   {url}");
        foreach (var other in ips.Skip(1))
            Console.WriteLine($"   (або http://{other}:{WebPort})");
        Console.WriteLine(" або наведи камеру айфона на QR-код:");
        Console.WriteLine("════════════════════════════════════════════");
        try
        {
            using var gen = new QRCodeGenerator();
            using var data = gen.CreateQrCode(url, QRCodeGenerator.ECCLevel.L);
            var ascii = new AsciiQRCode(data);
            Console.WriteLine(ascii.GetGraphic(1, "  ", "██"));
        }
        catch
        {
            // QR is optional
        }
        Console.WriteLine("Якщо Windows спитає про доступ до мережі — натисни «Дозволити».\n");
    }

    private static List<string> LocalAddresses()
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

    public static void Status(string text)
    {
        lock (logGate)
        {
            if (text == lastStatus) return;
            lastStatus = text;
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {text}");
        }
    }

    private static void UsbLoop()
    {
        bool reportedMissing = false;
        while (true)
        {
            try
            {
                var client = Usbmux.ConnectToDevice(IphoneAppPort, out _);
                if (client == null)
                {
                    Thread.Sleep(3000);
                    continue;
                }
                client.NoDelay = true;
                var stream = client.GetStream();
                var sink = new QueuedSink(bytes => stream.Write(bytes, 0, bytes.Length));
                AudioHub.Add(sink);
                Status("Застосунок «Звук з ПК» підключено по кабелю ✅");
                sink.WaitUntilDead();
                client.Dispose();
                Status("Застосунок на айфоні відключився.");
                reportedMissing = false;
            }
            catch
            {
                if (!reportedMissing) reportedMissing = true;
                Thread.Sleep(3000);
            }
        }
    }

    private static MMDevice? PickDevice()
    {
        var enumerator = new MMDeviceEnumerator();
        var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).ToList();

        var cable = devices.FirstOrDefault(d =>
            d.FriendlyName.Contains("CABLE Output", StringComparison.OrdinalIgnoreCase));
        if (cable != null) return cable;

        Console.WriteLine("Не знайшов VB-CABLE (пристрій «CABLE Output»).");
        Console.WriteLine("Встанови його з https://vb-audio.com/Cable/ і перезавантаж ноутбук.");
        if (devices.Count == 0) return null;

        Console.WriteLine("\nАбо вибери інший пристрій запису номером:");
        for (int i = 0; i < devices.Count; i++)
            Console.WriteLine($"  {i + 1}. {devices[i].FriendlyName}");
        Console.Write("Номер (Enter — вийти): ");
        var input = Console.ReadLine();
        if (int.TryParse(input, out var k) && k >= 1 && k <= devices.Count)
            return devices[k - 1];
        return null;
    }
}

/// A receiver of audio chunks with its own send thread, so one slow receiver never stalls the others.
internal sealed class QueuedSink
{
    private readonly BlockingCollection<byte[]> queue;
    private readonly ManualResetEventSlim dead = new(false);

    public QueuedSink(Action<byte[]> write, int capacity = 64)
    {
        queue = new BlockingCollection<byte[]>(capacity);
        new Thread(() =>
        {
            try
            {
                foreach (var chunk in queue.GetConsumingEnumerable())
                    write(chunk);
            }
            catch
            {
                // receiver went away
            }
            Kill();
        }) { IsBackground = true }.Start();
    }

    public bool IsDead => dead.IsSet;

    public void Send(byte[] chunk)
    {
        if (dead.IsSet) return;
        queue.TryAdd(chunk); // if the queue is full, drop the chunk instead of building up delay
    }

    public void Kill()
    {
        if (dead.IsSet) return;
        dead.Set();
        try { queue.CompleteAdding(); } catch { /* ignore */ }
    }

    public void WaitUntilDead() => dead.Wait();
}

internal static class AudioHub
{
    private static readonly object gate = new();
    private static readonly List<QueuedSink> sinks = new();

    public static void Add(QueuedSink sink)
    {
        lock (gate) sinks.Add(sink);
    }

    public static void Broadcast(byte[] chunk)
    {
        lock (gate)
        {
            sinks.RemoveAll(s => s.IsDead);
            foreach (var s in sinks) s.Send(chunk);
        }
    }
}

/// Captures audio from a WASAPI capture device and broadcasts it as 48 kHz stereo s16le.
internal static class Capture
{
    public static void Start(MMDevice device)
    {
        new Thread(() =>
        {
            while (true)
            {
                try
                {
                    RunOnce(device);
                }
                catch (Exception ex)
                {
                    Program.Status("Помилка запису звуку: " + ex.Message + ". Пробую знову…");
                }
                Thread.Sleep(1000);
            }
        }) { IsBackground = true }.Start();
    }

    private static void RunOnce(MMDevice device)
    {
        using var capture = new WasapiCapture(device, true, 10);
        var converter = new PcmConverter(capture.WaveFormat, Program.OutRate);
        using var stopped = new ManualResetEventSlim(false);

        capture.DataAvailable += (_, e) =>
        {
            var bytes = converter.Convert(e.Buffer, e.BytesRecorded);
            if (bytes.Length > 0) AudioHub.Broadcast(bytes);
        };
        capture.RecordingStopped += (_, _) => stopped.Set();

        capture.StartRecording();
        stopped.Wait();
    }
}

/// Minimal HTTP + WebSocket server: serves the player page and streams audio to it.
internal static class WebServer
{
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
                    long quality = width > 1280 ? 75 : 70;
                    sink = new QueuedSink(chunk => WriteFrame(stream, chunk), 2);
                    var videoSink = sink;
                    new Thread(() => VideoStreamer.Run(videoSink, screen, width, quality)) { IsBackground = true }.Start();
                    Program.Status($"Айфон дивиться екран {screen + 1} ✅");
                }
                else
                {
                    sink = new QueuedSink(chunk => WriteFrame(stream, chunk));
                    AudioHub.Add(sink);
                    Program.Status("Айфон підключився через браузер ✅");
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
                if (path == "/ws") Program.Status("Браузер на айфоні відключився.");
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

/// Converts any WASAPI capture format to 48 kHz stereo signed 16-bit little-endian.
internal sealed class PcmConverter
{
    private static readonly Guid FloatSubFormat = new("00000003-0000-0010-8000-00aa00389b71");

    private readonly int channels;
    private readonly int bytesPerSample;
    private readonly bool isFloat;
    private readonly double step;
    private double t;
    private float prevL, prevR;
    private bool havePrev;

    public PcmConverter(WaveFormat format, int outRate)
    {
        channels = Math.Max(1, format.Channels);
        bytesPerSample = Math.Max(1, format.BitsPerSample / 8);
        isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat ||
                  (format is WaveFormatExtensible ext && ext.SubFormat == FloatSubFormat);
        step = (double)format.SampleRate / outRate;
    }

    private float Read(byte[] b, int off)
    {
        if (isFloat)
            return bytesPerSample == 8 ? (float)BitConverter.ToDouble(b, off) : BitConverter.ToSingle(b, off);
        switch (bytesPerSample)
        {
            case 1: return (b[off] - 128) / 128f;
            case 2: return BitConverter.ToInt16(b, off) / 32768f;
            case 3:
                int v = b[off] | (b[off + 1] << 8) | ((sbyte)b[off + 2] << 16);
                return v / 8388608f;
            case 4: return BitConverter.ToInt32(b, off) / 2147483648f;
            default: return 0f;
        }
    }

    public byte[] Convert(byte[] buffer, int count)
    {
        int frameBytes = channels * bytesPerSample;
        int n = count / frameBytes;
        if (n == 0) return Array.Empty<byte>();

        // index 0 = last sample of previous block, 1..n = this block
        var L = new float[n + 1];
        var R = new float[n + 1];
        for (int i = 0; i < n; i++)
        {
            int off = i * frameBytes;
            float l = Read(buffer, off);
            float r = channels > 1 ? Read(buffer, off + bytesPerSample) : l;
            L[i + 1] = l;
            R[i + 1] = r;
        }
        if (!havePrev)
        {
            prevL = L[1];
            prevR = R[1];
            havePrev = true;
        }
        L[0] = prevL;
        R[0] = prevR;

        var output = new byte[((int)(n / step) + 2) * 4];
        int w = 0;
        while (t < n)
        {
            int i0 = (int)t;
            float f = (float)(t - i0);
            float l = L[i0] + f * (L[i0 + 1] - L[i0]);
            float r = R[i0] + f * (R[i0 + 1] - R[i0]);
            short sl = ToShort(l);
            short sr = ToShort(r);
            output[w++] = (byte)sl;
            output[w++] = (byte)(sl >> 8);
            output[w++] = (byte)sr;
            output[w++] = (byte)(sr >> 8);
            t += step;
        }
        t -= n;
        prevL = L[n];
        prevR = R[n];

        return w == output.Length ? output : output.AsSpan(0, w).ToArray();
    }

    private static short ToShort(float x)
    {
        int v = (int)MathF.Round(x * 32767f);
        if (v > short.MaxValue) v = short.MaxValue;
        if (v < short.MinValue) v = short.MinValue;
        return (short)v;
    }
}

/// Minimal usbmuxd client (Apple Mobile Device Service listens on 127.0.0.1:27015 on Windows).
/// Opens a TCP tunnel over the USB cable to a port on the iPhone.
internal static class Usbmux
{
    private const int MuxPort = 27015;
    private static int tag = 1;

    public static TcpClient? ConnectToDevice(int port, out string problem)
    {
        problem = "";
        int? deviceId;
        try
        {
            using var c = new TcpClient();
            c.Connect("127.0.0.1", MuxPort);
            c.ReceiveTimeout = 5000;
            var s = c.GetStream();
            Send(s, Plist(new Dictionary<string, object> { ["MessageType"] = "ListDevices" }));
            deviceId = FindUsbDevice(Receive(s));
        }
        catch (SocketException)
        {
            problem = "Не бачу службу Apple на ноутбуці.";
            return null;
        }

        if (deviceId == null)
        {
            problem = "Айфон по кабелю не знайдено.";
            return null;
        }

        var client = new TcpClient();
        try
        {
            client.Connect("127.0.0.1", MuxPort);
            client.ReceiveTimeout = 5000;
            var st = client.GetStream();
            int swapped = ((port & 0xFF) << 8) | ((port >> 8) & 0xFF);
            Send(st, Plist(new Dictionary<string, object>
            {
                ["MessageType"] = "Connect",
                ["DeviceID"] = deviceId.Value,
                ["PortNumber"] = swapped,
            }));
            var result = Receive(st);
            long number = result.TryGetValue("Number", out var v) ? System.Convert.ToInt64(v) : -1;
            if (number != 0)
            {
                client.Dispose();
                problem = "Застосунок «Звук з ПК» на айфоні не відкритий.";
                return null;
            }
            client.ReceiveTimeout = 0;
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static int? FindUsbDevice(Dictionary<string, object> resp)
    {
        if (!resp.TryGetValue("DeviceList", out var listObj) || listObj is not List<object> list) return null;
        foreach (var item in list)
        {
            if (item is not Dictionary<string, object> dev) continue;
            var props = dev.TryGetValue("Properties", out var p) ? p as Dictionary<string, object> : null;
            var conn = props != null && props.TryGetValue("ConnectionType", out var ct) ? ct as string : null;
            if (conn != null && !conn.Equals("USB", StringComparison.OrdinalIgnoreCase)) continue;
            object? id = null;
            if (dev.TryGetValue("DeviceID", out var a)) id = a;
            else if (props != null && props.TryGetValue("DeviceID", out var b)) id = b;
            if (id != null) return (int)System.Convert.ToInt64(id);
        }
        return null;
    }

    private static byte[] Plist(Dictionary<string, object> values)
    {
        values["ClientVersionString"] = "phonespeaker-1.0";
        values["ProgName"] = "PhoneSpeaker";
        values["kLibUSBMuxVersion"] = 3;

        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        sb.Append("<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n");
        sb.Append("<plist version=\"1.0\">\n<dict>\n");
        foreach (var kv in values)
        {
            sb.Append("\t<key>").Append(kv.Key).Append("</key>\n");
            switch (kv.Value)
            {
                case string s:
                    sb.Append("\t<string>").Append(System.Security.SecurityElement.Escape(s)).Append("</string>\n");
                    break;
                case int i:
                    sb.Append("\t<integer>").Append(i.ToString(CultureInfo.InvariantCulture)).Append("</integer>\n");
                    break;
                case long l:
                    sb.Append("\t<integer>").Append(l.ToString(CultureInfo.InvariantCulture)).Append("</integer>\n");
                    break;
                default:
                    throw new ArgumentException("Unsupported plist value");
            }
        }
        sb.Append("</dict>\n</plist>\n");
        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static void Send(NetworkStream s, byte[] payload)
    {
        var header = new byte[16];
        BitConverter.GetBytes(16 + payload.Length).CopyTo(header, 0);
        BitConverter.GetBytes(1).CopyTo(header, 4);
        BitConverter.GetBytes(8).CopyTo(header, 8);
        BitConverter.GetBytes(tag++).CopyTo(header, 12);
        s.Write(header, 0, header.Length);
        s.Write(payload, 0, payload.Length);
    }

    private static Dictionary<string, object> Receive(NetworkStream s)
    {
        var header = ReadExact(s, 16);
        int length = BitConverter.ToInt32(header, 0);
        if (length < 16 || length > 1 << 20) throw new IOException("bad usbmux reply");
        var body = ReadExact(s, length - 16);
        return ParsePlist(body) as Dictionary<string, object> ?? new Dictionary<string, object>();
    }

    private static byte[] ReadExact(NetworkStream s, int count)
    {
        var buf = new byte[count];
        int got = 0;
        while (got < count)
        {
            int r = s.Read(buf, got, count - got);
            if (r <= 0) throw new IOException("usbmux closed the connection");
            got += r;
        }
        return buf;
    }

    private static object ParsePlist(byte[] body)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using var reader = XmlReader.Create(new MemoryStream(body), settings);
        var doc = XDocument.Load(reader);
        var first = doc.Root?.Elements().FirstOrDefault();
        return first == null ? new Dictionary<string, object>() : ParseElement(first);
    }

    private static object ParseElement(XElement e)
    {
        switch (e.Name.LocalName)
        {
            case "dict":
                var dict = new Dictionary<string, object>();
                string? key = null;
                foreach (var child in e.Elements())
                {
                    if (child.Name.LocalName == "key") key = child.Value;
                    else if (key != null)
                    {
                        dict[key] = ParseElement(child);
                        key = null;
                    }
                }
                return dict;
            case "array":
                return e.Elements().Select(ParseElement).ToList();
            case "integer":
                return long.TryParse(e.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0L;
            case "real":
                return double.TryParse(e.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0.0;
            case "true":
                return true;
            case "false":
                return false;
            default:
                return e.Value;
        }
    }
}
