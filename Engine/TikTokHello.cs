using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace HotspotManager.Engine;

// Detect only visible TLS server_name metadata. Do not buffer streams, read URLs,
// save names, or infer an app from a shared CDN or UDP port alone.
internal static class TikTokHello
{
    private static int U16(ReadOnlySpan<byte> span, int at) =>
        BinaryPrimitives.ReadUInt16BigEndian(span[at..]);

    internal static (IPAddress Client, IPAddress Server)? Match(ReadOnlySpan<byte> ip)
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
        if (offset < 20 || offset >= tcp.Length || !IsTikTok(tcp[offset..])) return null;
        int start = v6 ? 8 : 12, size = v6 ? 16 : 4;
        var server = new IPAddress(ip.Slice(start + size, size));
        if (!AppDnsTracker.PublicDestination(server)) return null;
        return (new IPAddress(ip.Slice(start, size)), server);
    }

    // Accept a split ClientHello only if the entire SNI extension is already
    // available. Respect the declared record, handshake and extension lengths.
    private static bool IsTikTok(ReadOnlySpan<byte> data)
    {
        if (data.Length < 9 || data[0] != 22 || data[1] != 3 || data[5] != 1) return false;
        int record = U16(data, 3);
        int hello = (data[6] << 16) | U16(data, 7);
        if (record < 4 || record > 16384) return false;
        var body = data.Slice(9, Math.Min(data.Length - 9, Math.Min(record - 4, hello)));
        if (body.Length < 35 || body[0] != 3 || body[34] > 32) return false;
        int pos = 35 + body[34];
        if (pos + 2 > body.Length) return false;
        int suites = U16(body, pos);
        if (suites < 2 || (suites & 1) != 0) return false;
        pos += 2 + suites;
        if (pos >= body.Length || body[pos] == 0) return false;
        pos += 1 + body[pos];
        if (pos + 2 > body.Length) return false;
        int end = pos + 2 + U16(body, pos);
        if (end != hello) return false;
        pos += 2;
        while (pos + 4 <= body.Length)
        {
            int kind = U16(body, pos), size = U16(body, pos + 2);
            pos += 4;
            if (pos + size > body.Length) return false;
            if (kind == 0)
            {
                var names = body.Slice(pos, size);
                if (size is < 6 or > 258 || U16(names, 0) != size - 2 ||
                    names[2] != 0 || U16(names, 3) != size - 5) return false;
                foreach (byte b in names[5..])
                    if (!char.IsAsciiLetterOrDigit((char)b) && b != '-' && b != '.') return false;
                return NetworkPolicy.MatchesAppHost("tiktok.com", Encoding.ASCII.GetString(names[5..]));
            }
            pos += size;
        }
        return false;
    }
}
