using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace PhoneSpeaker;

/// Minimal mDNS responder: phones on the same Wi-Fi open http://phonespeaker.local whatever IP the laptop has now.
internal static class Mdns
{
    public const string HostName = "phonespeaker.local";

    public const int Port = 5353;
    private const int TypeA = 1, TypeNsec = 47, TypeAny = 255;
    private const int ClassIn = 1, ClassAny = 255;
    private const int TopBit = 0x8000; // "unicast reply wanted" in a question, "cache flush" in an answer
    private const int RefreshMs = 60000;
    private const int SioUdpConnReset = unchecked((int)0x9800000C);

    private static readonly IPAddress Group = IPAddress.Parse("224.0.0.251");
    private static long refreshAt;

    /// addresses: the laptop's current IPv4 addresses, asked again after every network change.
    public static void Start(Func<List<string>> addresses, Action<string> log)
    {
        try
        {
            // A second later, when the new address is ready to use.
            NetworkChange.NetworkAddressChanged += (_, _) =>
                Interlocked.Exchange(ref refreshAt, Environment.TickCount64 + 1000);
        }
        catch
        {
            // the periodic refresh is enough
        }
        new Thread(() => Loop(addresses, log)) { IsBackground = true }.Start();
    }

    private static void Loop(Func<List<string>> addresses, Action<string> log)
    {
        Socket? socket = null;
        var nets = new List<(IPAddress ip, IPAddress mask)>();
        var buf = new byte[65536];
        bool complained = false;
        while (true)
        {
            try
            {
                // Joined again now and then: Windows may forget the group after sleep or a Wi-Fi change.
                if (socket == null || Environment.TickCount64 >= Interlocked.Read(ref refreshAt))
                {
                    Interlocked.Exchange(ref refreshAt, Environment.TickCount64 + RefreshMs);
                    var before = nets;
                    nets = Networks(addresses());
                    var fresh = Open(nets);
                    socket?.Dispose();
                    socket = fresh;
                    foreach (var net in nets.Except(before)) Announce(socket, net.ip);
                }
                if (!socket.Poll(1000000, SelectMode.SelectRead)) continue;

                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int len = socket.ReceiveFrom(buf, ref from);
                var sender = (IPEndPoint)from;
                var ip = nets.FirstOrDefault(n => SameSubnet(n.ip, sender.Address, n.mask)).ip;
                if (ip == null) continue;
                var reply = BuildReply(buf[..len], ip, sender.Port != Port, out bool unicast);
                if (reply != null) Send(socket, reply, ip, unicast ? sender : new IPEndPoint(Group, Port));
            }
            catch (Exception ex)
            {
                if (!complained) log($"Адреса {HostName} тимчасово не працює: {ex.Message}");
                complained = true;
                try { socket?.Dispose(); } catch { /* ignore */ }
                socket = null;
                Thread.Sleep(2000);
            }
        }
    }

    private static Socket Open(List<(IPAddress ip, IPAddress mask)> nets)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            // The Windows DNS service listens on this port too.
            s.ExclusiveAddressUse = false;
            s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            s.IOControl(SioUdpConnReset, new byte[4], null); // a phone that left must not break receiving
            s.Bind(new IPEndPoint(IPAddress.Any, Port));
            s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
            s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.IpTimeToLive, 255);
            foreach (var net in nets)
            {
                try
                {
                    s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(Group, net.ip));
                }
                catch (SocketException)
                {
                    // this adapter has just gone, or two addresses share one adapter
                }
            }
            return s;
        }
        catch
        {
            s.Dispose();
            throw;
        }
    }

    /// Tells phones that remember the previous IP about the new one.
    private static void Announce(Socket socket, IPAddress ip) =>
        Send(socket, Packet(0, null, new[] { ARecord(ip, false) }, null), ip, new IPEndPoint(Group, Port));

    private static void Send(Socket socket, byte[] packet, IPAddress ip, IPEndPoint to)
    {
        try
        {
            socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, ip.GetAddressBytes());
            socket.SendTo(packet, to);
        }
        catch (SocketException)
        {
            // the network has just changed — the phone will ask again
        }
    }

    private static List<(IPAddress ip, IPAddress mask)> Networks(List<string> addresses)
    {
        var masks = new Dictionary<string, IPAddress>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            try
            {
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork) masks[ua.Address.ToString()] = ua.IPv4Mask;
            }
            catch (NetworkInformationException)
            {
                // this adapter has just gone
            }
        }
        return addresses.Where(masks.ContainsKey).Select(a => (IPAddress.Parse(a), masks[a])).ToList();
    }

    internal static bool SameSubnet(IPAddress a, IPAddress b, IPAddress mask)
    {
        byte[] x = a.GetAddressBytes(), y = b.GetAddressBytes(), m = mask.GetAddressBytes();
        for (int i = 0; i < 4; i++)
            if ((x[i] & m[i]) != (y[i] & m[i])) return false;
        return true;
    }

    /// The reply to one received packet, or null if it is not a question about our name.
    /// legacy: the sender is an ordinary DNS client (its port is not 5353) and expects an ordinary DNS reply.
    /// unicast: send the reply to the sender only, not to the whole group.
    internal static byte[]? BuildReply(byte[] query, IPAddress ip, bool legacy, out bool unicast)
    {
        unicast = legacy;
        if (query.Length < 12 || (query[2] & 0xF8) != 0) return null; // a reply, or not a standard query

        int count = U16(query, 4), pos = 12;
        bool wantsA = false, wantsOther = false, allQu = true;
        var questions = new List<byte[]>();
        for (int i = 0; i < count; i++)
        {
            var name = ReadName(query, ref pos);
            if (name == null || pos + 4 > query.Length) return null;
            int type = U16(query, pos), cls = U16(query, pos + 2);
            pos += 4;
            if (!name.Equals(HostName, StringComparison.OrdinalIgnoreCase)) continue;
            if ((cls & ~TopBit) != ClassIn && (cls & ~TopBit) != ClassAny) continue;
            if (type == TypeA || type == TypeAny) wantsA = true;
            else wantsOther = true;
            allQu &= (cls & TopBit) != 0;
            questions.Add(Bytes(w => { WriteName(w, name); W16(w, type); W16(w, cls); }));
        }
        if (questions.Count == 0) return null;
        unicast = legacy || allQu;

        var answers = new List<byte[]>();
        var extra = new List<byte[]>();
        if (wantsA) answers.Add(ARecord(ip, legacy));
        // "There is only an A record": otherwise iOS keeps waiting for an IPv6 address.
        if (wantsOther) (legacy ? extra : answers).Add(NsecRecord(legacy));
        return Packet(legacy ? U16(query, 0) : 0, legacy ? questions : null, answers, extra);
    }

    private static byte[] Packet(int id, ICollection<byte[]>? questions, ICollection<byte[]> answers, ICollection<byte[]>? extra) =>
        Bytes(w =>
        {
            W16(w, id);
            W16(w, 0x8400); // authoritative reply
            W16(w, questions?.Count ?? 0);
            W16(w, answers.Count);
            W16(w, 0);
            W16(w, extra?.Count ?? 0);
            foreach (var part in (questions ?? Array.Empty<byte[]>()).Concat(answers).Concat(extra ?? Array.Empty<byte[]>()))
                w.Write(part, 0, part.Length);
        });

    private static byte[] ARecord(IPAddress ip, bool legacy) => Record(TypeA, legacy, ip.GetAddressBytes());

    private static byte[] NsecRecord(bool legacy) => Record(TypeNsec, legacy, Bytes(w =>
    {
        WriteName(w, HostName);
        w.Write(new byte[] { 0, 1, 0x40 }, 0, 3); // type bitmap with A only
    }));

    private static byte[] Record(int type, bool legacy, byte[] data) => Bytes(w =>
    {
        WriteName(w, HostName);
        W16(w, type);
        W16(w, legacy ? ClassIn : ClassIn | TopBit);
        W16(w, 0);
        W16(w, legacy ? 10 : 120); // TTL, seconds
        W16(w, data.Length);
        w.Write(data, 0, data.Length);
    });

    /// Reads a possibly compressed name and moves pos past it; null if the packet is broken.
    private static string? ReadName(byte[] p, ref int pos)
    {
        var sb = new StringBuilder();
        int at = pos;
        bool jumped = false;
        while (at < p.Length)
        {
            int len = p[at];
            if (len == 0)
            {
                if (!jumped) pos = at + 1;
                return sb.ToString();
            }
            if ((len & 0xC0) == 0xC0)
            {
                if (at + 1 >= p.Length) return null;
                int target = U16(p, at) & 0x3FFF;
                if (target >= at) return null; // only backwards
                if (!jumped) pos = at + 2;
                jumped = true;
                at = target;
                continue;
            }
            if (len > 63 || at + 1 + len > p.Length || sb.Length + len > 255) return null;
            if (sb.Length > 0) sb.Append('.');
            for (int i = 1; i <= len; i++)
            {
                char c = (char)p[at + i];
                sb.Append(c == '.' ? '?' : c); // a dot inside a label is not a separator
            }
            at += 1 + len;
        }
        return null;
    }

    private static void WriteName(Stream w, string name)
    {
        foreach (var label in name.Split('.'))
        {
            var b = Encoding.ASCII.GetBytes(label);
            w.WriteByte((byte)b.Length);
            w.Write(b, 0, b.Length);
        }
        w.WriteByte(0);
    }

    private static byte[] Bytes(Action<Stream> write)
    {
        using var ms = new MemoryStream();
        write(ms);
        return ms.ToArray();
    }

    private static int U16(byte[] p, int i) => (p[i] << 8) | p[i + 1];

    private static void W16(Stream w, int v)
    {
        w.WriteByte((byte)(v >> 8));
        w.WriteByte((byte)v);
    }
}
