using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace PhoneSpeaker;

internal static class Program
{
    private const int IphonePort = 7777;
    private const int OutRate = 48000;
    private static string lastStatus = "";

    private static void Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.Title = "PhoneSpeaker — звук на айфон";
        Console.WriteLine("PhoneSpeaker — звук з ноутбука на айфон по кабелю");
        Console.WriteLine("Щоб вийти, просто закрий це вікно.\n");

        var device = PickDevice();
        if (device == null)
        {
            Console.WriteLine("\nНатисни Enter, щоб вийти.");
            Console.ReadLine();
            return;
        }

        Console.WriteLine($"Беру звук з: {device.FriendlyName}");
        Console.WriteLine("У Мікшері гучності Windows вибери для браузера/плеєра вивід «CABLE Input».\n");

        while (true)
        {
            TcpClient? client = null;
            try
            {
                client = Usbmux.ConnectToDevice(IphonePort, out var problem);
                if (client == null)
                {
                    Status(problem);
                    Thread.Sleep(2000);
                    continue;
                }

                Status("Підключено до айфона ✅  Звук іде на телефон.");
                Streamer.Run(device, client, OutRate);
            }
            catch (Exception ex)
            {
                Status("Зв'язок з айфоном втрачено (" + ex.Message + "). Перепідключаюсь…");
            }
            finally
            {
                client?.Dispose();
            }
            Thread.Sleep(1000);
        }
    }

    private static void Status(string text)
    {
        if (text == lastStatus) return;
        lastStatus = text;
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {text}");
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

/// Captures audio from a WASAPI capture device and sends it as 48 kHz stereo s16le.
internal static class Streamer
{
    public static void Run(MMDevice device, TcpClient client, int outRate)
    {
        client.NoDelay = true;
        client.SendTimeout = 5000;
        var stream = client.GetStream();

        using var capture = new WasapiCapture(device, true, 10);
        var converter = new PcmConverter(capture.WaveFormat, outRate);
        using var done = new ManualResetEventSlim(false);
        Exception? error = null;

        capture.DataAvailable += (_, e) =>
        {
            if (done.IsSet) return;
            try
            {
                var bytes = converter.Convert(e.Buffer, e.BytesRecorded);
                if (bytes.Length > 0) stream.Write(bytes, 0, bytes.Length);
            }
            catch (Exception ex)
            {
                error ??= ex;
                done.Set();
            }
        };
        capture.RecordingStopped += (_, e) =>
        {
            error ??= e.Exception ?? new Exception("запис звуку зупинився");
            done.Set();
        };

        capture.StartRecording();
        done.Wait();
        try { capture.StopRecording(); } catch { /* ignore */ }
        throw error ?? new Exception("невідома помилка");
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
            problem = "Не бачу службу Apple на ноутбуці. Встанови програму «Apple Devices» або iTunes з Microsoft Store.";
            return null;
        }

        if (deviceId == null)
        {
            problem = "Айфон не знайдено. Підключи його кабелем і, якщо попросить, натисни «Довіряти» на айфоні.";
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
                problem = "Айфон бачу, але застосунок «Звук з ПК» на ньому не відкритий. Відкрий його.";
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
        BitConverter.GetBytes(1).CopyTo(header, 4);      // protocol version 1
        BitConverter.GetBytes(8).CopyTo(header, 8);      // message type: plist
        BitConverter.GetBytes(tag++).CopyTo(header, 12); // tag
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
