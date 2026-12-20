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

/// One clock for audio and video timestamps (ms since PhoneSpeaker started).
internal static class Clock
{
    private static readonly System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
    public static double Ms => watch.Elapsed.TotalMilliseconds;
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

    /// Returns false if the chunk was dropped (receiver too slow) or the receiver is gone.
    public bool Send(byte[] chunk)
    {
        if (dead.IsSet) return false;
        try { return queue.TryAdd(chunk); } // if the queue is full, drop the chunk instead of building up delay
        catch { return false; }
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
            if (bytes.Length == 0) return;
            // [8 bytes: capture time of the first sample, ms][PCM 48 kHz stereo s16le]
            double ts = Clock.Ms - bytes.Length / 4 * 1000.0 / Program.OutRate;
            var msg = new byte[8 + bytes.Length];
            BitConverter.GetBytes(ts).CopyTo(msg, 0);
            Buffer.BlockCopy(bytes, 0, msg, 8, bytes.Length);
            AudioHub.Broadcast(msg);
        };
        capture.RecordingStopped += (_, _) => stopped.Set();

        capture.StartRecording();
        stopped.Wait();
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
