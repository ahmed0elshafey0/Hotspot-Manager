using System.Globalization;
using System.Net;

namespace HotspotManager.Engine;

// One bucket per direction. Captured frames cannot be queued: charge the entire
// crossing frame and repay its debt before asking WFP to reopen that direction.
internal sealed class RateBudget
{
    private long _rate, _last;
    private double _credit;
    private double Capacity => Math.Max(1536, _rate * 0.15);
    // At normal link speeds reopen after ~30 ms instead of 120 ms. Leave
    // enough credit for a full frame at low rates, preserving accumulated debt.
    private double ReopenAt => Math.Max(1536 * 0.8, _rate * 0.030);
    public bool Blocked { get; private set; }

    public void Configure(long bytesPerSecond, long now)
    {
        if (_rate == bytesPerSecond) return;
        _rate = bytesPerSecond;
        _last = now;
        _credit = Capacity;
        Blocked = false;
    }

    public bool Observe(long now, int bytes)
    {
        if (_rate == 0) return false;
        if (now > _last)
        {
            // While denied, timer jitter must not discard earned bytes at the
            // instant of reopening. Bound compensation to one 25 ms timer tick.
            var ceiling = Capacity + (Blocked ? _rate * 0.025 : 0);
            _credit = Math.Min(ceiling, _credit + (now - _last) * (_rate / 1000d));
            _last = now;
        }
        if (Blocked && _credit < ReopenAt) return true;
        _credit -= bytes;
        Blocked = _credit <= 0;
        return false;
    }
}

internal readonly record struct ClientFilterPolicy(bool PermitInbound, bool BlockOutbound);

internal static class NetworkPolicy
{
    // Mbps is useful throughput. Compensate for actual link, IP and transport
    // headers on bulk traffic, bounded to 6% even for tiny control packets.
    // The independent usage counters always charge the complete captured frame.
    internal static int RateCharge(ReadOnlySpan<byte> ip,int frameBytes)
    {
        if(ip.Length<20) return frameBytes;
        int header,protocol;
        switch(ip[0]>>4)
        {
            case 4:
                header=(ip[0]&15)*4;
                if(header<20 || (ip[6]&0x3f)!=0 || ip[7]!=0) return frameBytes;
                protocol=ip[9];
                break;
            case 6 when ip.Length>=40:
                header=40;
                protocol=ip[6];
                break;
            default: return frameBytes;
        }
        int transport=protocol switch
        {
            6 when ip.Length>=header+20 => (ip[header+12]>>4)*4,
            17 => 8,
            _ => 0
        };
        if(transport==0 || protocol==6 && transport<20 || ip.Length<=header+transport) return frameBytes;
        return Math.Max(frameBytes-frameBytes*6/100,ip.Length-header-transport);
    }

    public static bool TryRate(string input, out decimal value)
    {
        var normalized = input.Trim().Replace(',', '.').Replace('٫', '.');
        return decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
            && (value == 0 || value is >= 0.01m and <= 10000m);
    }

    public static string[] Hosts(string domain)
    {
        var root = domain.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && domain[4..].Contains('.')
            ? domain[4..] : domain;
        // Saved web rules also cover the native client's API and fallback hosts.
        // Keep explicit subdomain rules narrow and avoid provider-wide IP ranges.
        if (Profile(domain) == "facebook.com")
        {
            return [
                "facebook.com", "www.facebook.com", "m.facebook.com", "mobile.facebook.com", "web.facebook.com",
                "graph.facebook.com", "b-graph.facebook.com", "b-graph-fallback.facebook.com",
                "api.facebook.com", "b-api.facebook.com", "gateway.facebook.com",
                "upload.facebook.com", "connect.facebook.com", "edge-chat.facebook.com", "edge-mqtt.facebook.com", "mqtt-mini.facebook.com", "star.fallback.c10r.facebook.com"
            ];
        }
        if (Profile(domain) == "instagram.com")
            return [
                "instagram.com", "www.instagram.com", "i.instagram.com", "b.i.instagram.com",
                "graph.instagram.com", "api.instagram.com", "scontent.cdninstagram.com",
                "static.cdninstagram.com", "edge-chat.instagram.com"
            ];
        if (Profile(domain) == "tiktok.com")
            return [
                "tiktok.com", "www.tiktok.com", "m.tiktok.com", "vm.tiktok.com", "vt.tiktok.com",
                "api.tiktok.com", "api.tiktokv.com", "api16-normal-c-useast1a.tiktokv.com",
                "api16-normal-c-useast2a.tiktokv.com", "api16-normal-c-alisg.tiktokv.com",
                "api16-normal-c-useast1a.tiktokv.us", "api16-normal-c-useast2a.tiktokv.us",
                "api16-normal-c-eu.tiktokv.com",
                "api16-normal-c-uk.tiktokv.com", "api16-normal-c-sg.tiktokv.com",
                "api16-normal-useast5.us.tiktokv.com", "api16-normal-alisg.tiktokv.com",
                "api16-core-c-alisg.tiktokv.com",
                "mon.tiktokv.com", "log.tiktokv.com", "www.tiktokv.com",
                "api16-normal-c-useast1a.tiktokv.eu", "api16-normal-c-alisg.tiktokv.eu",
                "api16-normal-c-alisg.musical.ly", "api16-normal-c-useast1a.musical.ly",
                "api16-normal-c-useast2a.musical.ly", "api16-normal-c-useast1a.tiktokv.net",
                "api16-normal-useast1a.tiktokv.com", "api16-normal-useast2a.tiktokv.com",
                "api16-core-useast1a.tiktokv.com", "api16-core-alisg.tiktokv.com",
                "v16m.tiktokcdn.com", "v19.tiktokcdn.com", "v16-webapp-prime.tiktok.com",
                "v16-webapp.tiktok.com", "p16-sign.tiktokcdn.com", "p16-sign-va.tiktokcdn.com"
            ];
        if (Profile(domain) == "youtube.com")
            return ["youtube.com", "www.youtube.com", "m.youtube.com", "youtu.be",
                "youtubei.googleapis.com", "youtube.googleapis.com", "i.ytimg.com"];
        if (Profile(domain) == "linkedin.com")
            return [
                "linkedin.com", "www.linkedin.com", "m.linkedin.com", "api.linkedin.com",
                "mobile.linkedin.com", "media.licdn.com", "static.licdn.com",
                "static-exp1.licdn.com", "media-exp1.licdn.com", "dms.licdn.com", "realtime.linkedin.com"
            ];
        return [root, "www." + root];
    }

    internal static string Profile(string domain)
    {
        var name = domain.TrimEnd('.').ToLowerInvariant();
        if (name.StartsWith("www.", StringComparison.Ordinal)) name = name[4..];
        return name switch
        {
            "tiktok.com" or "tiktokv.com" or "tiktokcdn.com" or "m.tiktok.com" or "vm.tiktok.com" or "vt.tiktok.com" => "tiktok.com",
            "instagram.com" or "m.instagram.com" => "instagram.com",
            "youtube.com" or "m.youtube.com" or "youtu.be" => "youtube.com",
            "linkedin.com" or "m.linkedin.com" or "mobile.linkedin.com" => "linkedin.com",
            "facebook.com" or "m.facebook.com" or "mobile.facebook.com" or "web.facebook.com" => "facebook.com",
            _ => ""
        };
    }

    internal static bool MatchesSite(string domain, string host)
    {
        // Match the same root and www alias that Hosts resolves for WFP.
        if (domain.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && domain[4..].Contains('.'))
            domain = domain[4..];
        return host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase) || MatchesAppHost(domain, host);
    }

    public static bool MatchesAppHost(string domain, string host)
    {
        bool Under(string root) => host.Equals(root, StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith("." + root, StringComparison.OrdinalIgnoreCase);
        return Profile(domain) switch
        {
            "tiktok.com" => Under("tiktok.com") || Under("tiktokv.com") || Under("tiktokv.us") ||
                Under("tiktokcdn.com") || Under("tiktokcdn-us.com") || Under("tiktokcdn-eu.com") ||
                Under("tiktokcdn-in.com") || Under("tiktokrow-cdn.com") || Under("tiktokcdn-eu.net") ||
                Under("tiktokcdn-us.net") || Under("tiktokv.eu") || Under("tiktokv.net") || Under("musical.ly") ||
                Under("tiktokcdn.live") || Under("tiktokcdn.net") || Under("tiktokstatic.com") ||
                Under("tiktoklive.com") || Under("tiktokcdn-us.org") || Under("tiktokcdn-eu.org") ||
                Under("ttlivecdn.com") || Under("muscdn.com") || Under("p16-tiktokcdn-com.akamaized.net") ||
                Under("tiktokcdn-eu.com.ttdns3.com") || Under("ttlivecdn.com.c.bytefcdn-oversea.com") ||
                Under("tiktok.tps.dv.tech") ||
                (host.StartsWith("p16-tiktok-", StringComparison.OrdinalIgnoreCase) && Under("ibyteimg.com")) ||
                (host.StartsWith("tiktokv.", StringComparison.OrdinalIgnoreCase) && Under("edgesuite.net")),
            "instagram.com" => Under("instagram.com") || Under("cdninstagram.com"),
            "youtube.com" => Under("youtube.com") || Under("youtu.be") || Under("youtube-nocookie.com") ||
                Under("youtubei.googleapis.com") || Under("youtube.googleapis.com") || Under("ytimg.com") || Under("googlevideo.com"),
            "linkedin.com" => Under("linkedin.com") || Under("licdn.com"),
            "facebook.com" => Under("facebook.com") || Under("fbcdn.net") || Under("facebook.net"),
            _ => false
        };
    }

    // Only supplement an associated client's missing IPv4 address. Never grant
    // access based on an offline MAC or an address saved in device history.
    public static bool HasIPv4(IEnumerable<string> values) => values.Any(value =>
        IPAddress.TryParse(value, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && Usable(ip));

    public static IReadOnlyList<string> SupplementIPv4(IReadOnlyList<string> reported, IReadOnlyList<string>? neighbors)
    {
        if (HasIPv4(reported) || neighbors is not [var address] || !HasIPv4(neighbors)) return reported;
        return [address, .. reported];
    }

    // Unknown clients have no permit. Leave DHCP replies available to them.
    // On revocation, stop existing downstream traffic as well as new requests.
    public static ClientFilterPolicy ClientFilters(bool blocked, bool wasAllowed, bool uploadLimited, bool downloadLimited) =>
        new(!blocked && !uploadLimited, (blocked && wasAllowed) || downloadLimited);

    internal static ClientFilterPolicy AssociationFilters(bool blocked, bool associated, ref bool wasAllowed,
        bool uploadLimited, bool downloadLimited)
    {
        if (!associated) wasAllowed = false;
        return ClientFilters(blocked, wasAllowed, associated && uploadLimited, associated && downloadLimited);
    }

    public static bool Usable(IPAddress address) =>
        !IPAddress.IsLoopback(address) && !address.Equals(IPAddress.Any) &&
        !address.Equals(IPAddress.IPv6Any) && !address.IsIPv6Multicast &&
        !address.IsIPv6LinkLocal && !address.Equals(IPAddress.Broadcast) &&
        (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || address.GetAddressBytes()[0] < 224);
}


// Accessed on the UI dispatcher. Never extend a stale entry by reading it back from disk.
internal sealed class WebsiteAddressCache
{
    private readonly Dictionary<IPAddress, DateTime> _expires = new();
    private readonly Dictionary<string, DateTime> _observed = new(StringComparer.OrdinalIgnoreCase);
    public WebsiteAddressCache(IEnumerable<IPAddress> saved, DateTime now) => Remember(saved, now);

    public void Remember(IEnumerable<IPAddress> addresses, DateTime now)
    {
        foreach (var ip in addresses.Where(AppDnsTracker.PublicDestination))
            _expires[ip] = now.AddMinutes(10);
        if (_expires.Count > 512)
            foreach (var ip in _expires.OrderBy(x => x.Value).Take(_expires.Count - 512).Select(x => x.Key).ToArray())
                _expires.Remove(ip);
    }

    public HashSet<IPAddress> Current(DateTime now)
    {
        foreach (var pair in _expires.Where(x => x.Value <= now || x.Value-now>TimeSpan.FromMinutes(10)).ToArray()) _expires.Remove(pair.Key);
        return _expires.Keys.ToHashSet();
    }

    public bool Observe(string domain, string host, DateTime now)
    {
        if (!NetworkPolicy.MatchesSite(domain, host)) return false;
        foreach (var pair in _observed.Where(x => x.Value <= now || x.Value-now>TimeSpan.FromMinutes(1)).ToArray()) _observed.Remove(pair.Key);
        return _observed.Count < 64 && _observed.TryAdd(host, now.AddMinutes(1));
    }
}
