using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace HotspotManager.Engine;

// Only reassemble the first visible ClientHello. Bound memory and lifetime.
internal sealed class TikTokHello
{
    private static int U16(ReadOnlySpan<byte> span, int at) =>
        BinaryPrimitives.ReadUInt16BigEndian(span[at..]);

    private readonly record struct Key(string Mac, IPAddress Client, IPAddress Server, int Port);
    private sealed record Partial(uint Next, long Until, byte[] Bytes, int Segments);
    private readonly Dictionary<Key, Partial> _pending = new();
    private long _sweep;
    internal void Clear() { lock (_pending) _pending.Clear(); }
    internal void Expire(long now)
    {
        lock (_pending)
        {
            if (now < _sweep) return;
            _sweep = now + 1000;
            foreach (var pair in _pending.Where(p => p.Value.Until <= now).ToArray()) _pending.Remove(pair.Key);
        }
    }

    internal static (IPAddress Client, IPAddress Server)? Match(ReadOnlySpan<byte> ip)
    {
        var result = new TikTokHello().Observe(ip, "", 0);
        return result is { } hit && NetworkPolicy.MatchesAppHost("tiktok.com", hit.Host)
            ? (hit.Client, hit.Server) : null;
    }

    internal (IPAddress Client, IPAddress Server, string Host)? Observe(ReadOnlySpan<byte> ip, string mac, long now)
    {
        if (ip.Length < 40) return null;
        bool v6 = ip[0] >> 4 == 6;
        int header = v6 ? 40 : (ip[0] & 15) * 4;
        if (v6 ? ip[6] != 6 : (ip[0] >> 4 != 4 || ip[9] != 6 ||
            header < 20 || (U16(ip, 6) & 0x3fff) != 0)) return null;
        int length = v6 ? 40 + U16(ip, 4) : U16(ip, 2);
        if (length > ip.Length || length < header + 20) return null;
        var tcp = ip[header..length];
        if (U16(tcp, 2) != 443) return null;
        int offset = (tcp[12] >> 4) * 4;
        if (offset < 20 || offset >= tcp.Length) return null;
        var data = tcp[offset..];
        lock (_pending)
        {
            if (data[0] != 22 && _pending.Count == 0) return null;
            int start = v6 ? 8 : 12, size = v6 ? 16 : 4;
            var client = new IPAddress(ip.Slice(start, size));
            var server = new IPAddress(ip.Slice(start + size, size));
            if (!AppDnsTracker.PublicDestination(server)) return null;
            var key = new Key(mac, client, server, U16(tcp, 0));
            var seq = BinaryPrimitives.ReadUInt32BigEndian(tcp[4..]);
            uint next = unchecked(seq + (uint)data.Length);
            long until = now + 3000;
            int segments = 1;
            if (_pending.TryGetValue(key, out var prev) && prev.Until > now && prev.Next == seq)
            {
                _pending.Remove(key);
                if (prev.Segments >= 12 || prev.Bytes.Length + data.Length > 16389) return null;
                byte[] merged = new byte[prev.Bytes.Length + data.Length];
                prev.Bytes.CopyTo(merged, 0);
                data.CopyTo(merged.AsSpan(prev.Bytes.Length));
                data = merged;
                until = prev.Until;
                segments += prev.Segments;
            }
            if (data[0] != 22 || (data.Length > 1 && data[1] != 3) || (data.Length > 5 && data[5] != 1))
                return null;
            if (ServerName(data) is { } name)
            {
                _pending.Remove(key);
                return (client, server, name);
            }
            if (_pending.Count < 128 && (data.Length < 5 ||
                (U16(data, 3) <= 16384 && data.Length < 5 + U16(data, 3))))
                _pending[key] = new Partial(next, until, data.ToArray(), segments);
            return null;
        }
    }

    // Accept a split ClientHello only if the entire SNI extension is already
    // available. Respect the declared record, handshake and extension lengths.
    private static string? ServerName(ReadOnlySpan<byte> data)
    {
        if (data.Length < 9 || data[0] != 22 || data[1] != 3 || data[5] != 1) return null;
        int record = U16(data, 3);
        int hello = (data[6] << 16) | U16(data, 7);
        if (record < 4 || record > 16384) return null;
        var body = data.Slice(9, Math.Min(data.Length - 9, Math.Min(record - 4, hello)));
        if (body.Length < 35 || body[0] != 3 || body[34] > 32) return null;
        int pos = 35 + body[34];
        if (pos + 2 > body.Length) return null;
        int suites = U16(body, pos);
        if (suites < 2 || (suites & 1) != 0) return null;
        pos += 2 + suites;
        if (pos >= body.Length || body[pos] == 0) return null;
        pos += 1 + body[pos];
        if (pos + 2 > body.Length) return null;
        int end = pos + 2 + U16(body, pos);
        if (end != hello) return null;
        pos += 2;
        while (pos + 4 <= body.Length)
        {
            int kind = U16(body, pos), size = U16(body, pos + 2);
            pos += 4;
            if (pos + size > body.Length) return null;
            if (kind == 0)
            {
                var names = body.Slice(pos, size);
                if (size is < 6 or > 258 || U16(names, 0) != size - 2 ||
                    names[2] != 0 || U16(names, 3) != size - 5) return null;
                foreach (byte b in names[5..])
                    if (!char.IsAsciiLetterOrDigit((char)b) && b != '-' && b != '.') return null;
                return Encoding.ASCII.GetString(names[5..]).ToLowerInvariant();
            }
            pos += size;
        }
        return null;
    }
}
