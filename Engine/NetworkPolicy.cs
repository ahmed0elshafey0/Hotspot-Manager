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
            _credit = Math.Min(Capacity, _credit + (now - _last) * (_rate / 1000d));
            _last = now;
        }
        if (Blocked && _credit < Capacity * 0.8) return true;
        _credit -= bytes;
        Blocked = _credit <= 0;
        return false;
    }
}

internal static class NetworkPolicy
{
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
        if (root.ToLowerInvariant() is "facebook.com" or "m.facebook.com" or "mobile.facebook.com" or "web.facebook.com")
        {
            return [
                "facebook.com", "www.facebook.com", "m.facebook.com", "mobile.facebook.com", "web.facebook.com",
                "graph.facebook.com", "b-graph.facebook.com", "b-graph-fallback.facebook.com",
                "api.facebook.com", "b-api.facebook.com", "gateway.facebook.com",
                "edge-mqtt.facebook.com", "mqtt-mini.facebook.com", "star.fallback.c10r.facebook.com"
            ];
        }
        return [root, "www." + root];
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

    // Permit only addresses currently attributed to an approved MAC. An address
    // claimed by multiple MACs is ambiguous and deliberately not allowed.
    public static IPAddress[] ApprovedSources(IEnumerable<HotspotClientAddresses> clients, Func<string, bool> approved)
    {
        var owners = new Dictionary<IPAddress, HashSet<string>>();
        foreach (var client in clients)
        foreach (var value in client.IpAddresses)
        {
            if (!IPAddress.TryParse(value, out var ip)) continue;
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (!Usable(ip)) continue;
            // The WFP address condition does not include an IPv6 scope ID.
            ip = new IPAddress(ip.GetAddressBytes());
            if (!owners.TryGetValue(ip, out var macs)) owners[ip] = macs = new(StringComparer.OrdinalIgnoreCase);
            macs.Add(client.MacAddress);
        }
        return owners.Where(pair => pair.Value.Count == 1 && approved(pair.Value.Single()))
            .Select(pair => pair.Key).ToArray();
    }

    public static bool Usable(IPAddress address) =>
        !IPAddress.IsLoopback(address) && !address.Equals(IPAddress.Any) &&
        !address.Equals(IPAddress.IPv6Any) && !address.IsIPv6Multicast &&
        !address.IsIPv6LinkLocal && !address.Equals(IPAddress.Broadcast) &&
        (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || address.GetAddressBytes()[0] < 224);
}
