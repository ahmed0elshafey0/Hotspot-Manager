using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace HotspotManager.Engine;

// Correlate plaintext UDP DNS replies with a recent request from the same client.
// Only follow answers for the requested name and its CNAME chain.
internal sealed class AppDnsTracker
{
    private readonly record struct Key(string Mac, IPAddress Client, IPAddress Resolver, int Port, int Id, string Host, int Type);
    private readonly Dictionary<Key, long> _pending = new();
    private HashSet<IPAddress> _trusted = new();
    public void SetResolvers(IEnumerable<IPAddress> configured)
    {
        _trusted = configured.Concat(new[] { "1.1.1.1", "1.0.0.1", "1.1.1.3", "1.0.0.3",
            "8.8.8.8", "8.8.4.4", "9.9.9.9", "2606:4700:4700::1111", "2001:4860:4860::8888" }
            .Select(IPAddress.Parse)).ToHashSet();
    }
    private static int U16(ReadOnlySpan<byte> data, int pos) => BinaryPrimitives.ReadUInt16BigEndian(data.Slice(pos, 2));

    internal (string Host, IPAddress[] Addresses, IPAddress Client)? Observe(byte[] frame, int ip, string mac, bool outbound, bool family = false, Func<string,bool>? scoped = null)
    {
        if (ip < 0 || frame.Length - ip < 20) return null;
        var v6 = frame[ip] >> 4 == 6;
        int udp;
        if (v6)
        {
            if (frame[ip + 6] != 17) return null;
            udp = ip + 40;
        }
        else
        {
            if ((frame[ip] >> 4) != 4 || frame[ip + 9] != 17 || (U16(frame, ip + 6) & 0x3fff) != 0) return null;
            udp = ip + 4 * (frame[ip] & 15);
            if (udp < ip + 20) return null;
        }
        if (frame.Length - udp < 25 || U16(frame, udp + (outbound ? 2 : 0)) != 53) return null;
        int length = U16(frame, udp + 4);
        if (length < 25 || length > frame.Length - udp) return null;
        var data = frame.AsSpan(udp + 8, length - 8);
        var flags = U16(data, 2);
        if ((flags & 0xfa0f) != (outbound ? 0 : 0x8000) || U16(data, 4) != 1) return null;
        int pos = 12;
        var host = Name(data, ref pos);
        if (host == null || pos + 4 > data.Length || U16(data, pos + 2) != 1 ||
            !(scoped?.Invoke(host) == true || (family && FamilyDomains.Current.Matches(host)) || NetworkPolicy.MatchesAppHost("instagram.com", host) || NetworkPolicy.MatchesAppHost("tiktok.com", host) || NetworkPolicy.MatchesAppHost("facebook.com", host) ||
              NetworkPolicy.MatchesAppHost("linkedin.com", host) || NetworkPolicy.MatchesAppHost("youtube.com", host))) return null;
        int type = U16(data, pos);
        if (type != 1 && type != 28) return null;
        pos += 4;
        int addr = ip + (v6 ? 8 : 12), size = v6 ? 16 : 4;
        var key = new Key(mac, new IPAddress(frame.AsSpan(addr + (outbound ? 0 : size), size)),
            new IPAddress(frame.AsSpan(addr + (outbound ? size : 0), size)),
            U16(frame, udp + (outbound ? 0 : 2)), U16(data, 0), host, type);
        if (!_trusted.Contains(key.Resolver)) return null;
        long now = Environment.TickCount64;
        lock (_pending)
        {
            if (outbound)
            {
                if (_pending.Count >= 512)
                    foreach (var item in _pending.Where(p => p.Value < now).ToArray()) _pending.Remove(item.Key);
                if (_pending.Count < 512) _pending[key] = now + 10000;
                return null;
            }
            if (!_pending.Remove(key, out var expires) || expires < now) return null;
        }
        // DNS does not require the CNAME to precede its target in the answer.
        var aliases = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var records = new List<(string Owner, IPAddress Address)>();
        int count = U16(data, 6);
        if (count > 64) return null;
        for (int i = 0; i < count; i++)
        {
            var owner = Name(data, ref pos);
            if (owner == null || pos + 10 > data.Length) return null;
            int rr = U16(data, pos), cls = U16(data, pos + 2), bytes = U16(data, pos + 8);
            pos += 10;
            if (pos + bytes > data.Length) return null;
            if (cls == 1)
            {
                if (rr == 5)
                {
                    int alias = pos;
                    var name = Name(data, ref alias);
                    if (name == null || alias != pos + bytes) return null;
                    if (aliases.TryGetValue(owner, out var prior) &&
                        !StringComparer.OrdinalIgnoreCase.Equals(prior,name)) return null;
                    aliases[owner] = name;
                }
                else if (rr == type && bytes == (type == 1 ? 4 : 16))
                {
                    var address = new IPAddress(data.Slice(pos, bytes));
                    if (PublicDestination(address)) records.Add((owner,address));
                }
            }
            pos += bytes;
        }
        var target = host;
        for (int depth = 0; aliases.TryGetValue(target, out var next); depth++)
        {
            if (depth >= 16) return null;
            target = next;
        }
        var result = records.Where(r => StringComparer.OrdinalIgnoreCase.Equals(target,r.Owner))
            .Select(r => r.Address).Distinct().ToArray();
        return result.Length == 0 ? null : (host, result, key.Client);
    }

    internal static bool PublicDestination(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        if (b.Length == 16) return (b[0] & 0xe0) == 0x20;
        return NetworkPolicy.Usable(ip) && b[0] is not (0 or 10 or 127) &&
            !(b[0] == 192 && b[1] == 168) && !(b[0] == 172 && b[1] is >= 16 and <= 31) &&
            !(b[0] == 169 && b[1] == 254) && !(b[0] == 100 && b[1] is >= 64 and <= 127);
    }

    private static string? Name(ReadOnlySpan<byte> data, ref int pos)
    {
        var name = new StringBuilder();
        int cursor = pos, resume = -1;
        for (int steps = 0; steps < 64 && cursor < data.Length; steps++)
        {
            int n = data[cursor++];
            if (n == 0)
            {
                pos = resume < 0 ? cursor : resume;
                return name.ToString().ToLowerInvariant();
            }
            if ((n & 192) == 192)
            {
                if (cursor >= data.Length) return null;
                int offset = ((n & 63) << 8) | data[cursor++];
                if (offset >= cursor - 2) return null;
                if (resume < 0) resume = cursor;
                cursor = offset;
                continue;
            }
            if (n > 63 || cursor + n > data.Length || name.Length + n > 253) return null;
            if (name.Length > 0) name.Append('.');
            for (int i = 0; i < n; i++)
            {
                char c = (char)data[cursor++];
                if (!char.IsAsciiLetterOrDigit(c) && c != '-') return null;
                name.Append(c);
            }
        }
        return null;
    }
}

// Separate, read-only domain data. Never match substrings or resolve the whole list.
internal sealed class FamilyDomains
{
    internal const string Profile = "#family";
    private static readonly Lazy<FamilyDomains> Installed = new(() =>
        Load(System.IO.Path.GetDirectoryName(Environment.ProcessPath!)!));
    internal static FamilyDomains Current => Installed.Value;
    private readonly HashSet<string> _domains = new(StringComparer.OrdinalIgnoreCase);
    internal int Count => _domains.Count;
    internal static FamilyDomains Load(string root)
    {
        try
        {
            var file = System.IO.Path.Combine(root, "Family", "nsfw-onlydomains.txt");
            if (new System.IO.FileInfo(file).Length <= 16000000)
                return new FamilyDomains(System.IO.File.ReadLines(file));
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
        return new FamilyDomains([]);
    }

    internal FamilyDomains(IEnumerable<string> lines)
    {
        foreach (var raw in lines)
        {
            string name = raw.Trim().TrimEnd('.');
            if (name.Length is < 3 or > 253 || !name.Contains('.') || name.StartsWith('.') ||
                !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')) continue;
            _domains.Add(name);
        }
    }

    internal bool Matches(string host)
    {
        if (Count == 0 || host.Length > 254) return false;
        host = host.TrimEnd('.');
        if (host.Equals("nudity.testcategory.com", StringComparison.OrdinalIgnoreCase)) return true;
        while (true)
        {
            if (_domains.Contains(host)) return true;
            int dot = host.IndexOf('.');
            if (dot < 0 || !host.AsSpan(dot + 1).Contains('.')) return false;
            host = host[(dot + 1)..];
        }
    }
}
