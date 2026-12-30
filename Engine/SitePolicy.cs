using System.Net;

namespace HotspotManager.Engine;

// Empty clients means every device. Day zero is Sunday, matching DayOfWeek.
public sealed record SiteRule(Guid Id, string Domain, string[] Clients, int Days, int Start, int End,
    double Down, double Up, bool Enabled = true)
{
    public bool Limited => Down > 0 || Up > 0;
    public bool AppliesTo(string mac) => Clients.Length == 0 || Clients.Contains(mac, StringComparer.OrdinalIgnoreCase);
    public bool Matches(string host) => NetworkPolicy.MatchesSite(Domain, host);

    public bool Active(DateTime local)
    {
        if (!Enabled || Days == 0) return Enabled;
        int minute = local.Hour * 60 + local.Minute;
        var day = (int)local.DayOfWeek;
        if (Start < End) return (Days & (1 << day)) != 0 && minute >= Start && minute < End;
        if (minute < End) day = (day + 6) % 7;
        return (minute >= Start || minute < End) && (Days & (1 << day)) != 0;
    }
}

internal readonly record struct SiteFlow(IPAddress Client, IPAddress Server, bool Download);

// One budget per device, rule and direction, shared across the site's servers.
internal sealed class SitePolicy
{
    private sealed class Budget
    {
        public RateBudget Down = new(), Up = new();
    }
    private readonly object _gate = new();
    private SiteRule[] _rules = [];
    private Dictionary<string, IPAddress[]> _resolved = new();
    private readonly Dictionary<(Guid Id, string Mac), Budget> _budgets = new();
    private readonly Dictionary<(Guid Id, string Mac, IPAddress Server), long> _learned = new();
    private readonly Dictionary<(string Mac, IPAddress Server), List<Budget>> _meters = new();
    private readonly HashSet<SiteFlow> _blocks = new();
    private readonly Dictionary<IPAddress,string> _owners = new();
    private bool _dirty;
    private long _expire;
    public volatile bool Enabled;

    public void Configure(SiteRule[] rules, Dictionary<string, IPAddress[]> resolved)
    {
        lock (_gate)
        {
            // An edit keeps the row ID. Never transfer learned addresses or rate
            // debt to a replacement domain, or to a client removed from scope.
            var retained = rules.Join(_rules, r => r.Id, old => old.Id,
                (r, old) => (r, old)).Where(p => p.r.Domain == p.old.Domain)
                .ToDictionary(p => p.r.Id, p => p.r);
            bool Keep(Guid id, string mac) => retained.TryGetValue(id, out var r) && r.AppliesTo(mac);
            foreach (var k in _learned.Keys.Where(k => !Keep(k.Id, k.Mac)).ToArray()) _learned.Remove(k);
            foreach (var k in _budgets.Keys.Where(k => !Keep(k.Id, k.Mac)).ToArray()) _budgets.Remove(k);
            _rules = rules;
            _resolved = resolved;
            Enabled = rules.Length != 0;
            _dirty = true;
        }
    }

    public void Clients(IEnumerable<(string Mac, IPAddress Ip)> pairs)
    {
        lock (_gate)
        {
            _owners.Clear();
            foreach (var (mac, ip) in pairs)
                if (!_owners.TryAdd(ip,mac) && _owners[ip] != mac) _owners[ip] = ""; // ambiguous lease
            foreach (var key in _budgets.Keys.Where(k => !_owners.ContainsValue(k.Mac)).ToArray()) _budgets.Remove(key);
            _dirty = true;
        }
    }

    public bool DenyAddress(IPAddress ip,string host)
    {
        lock (_gate) return _owners.TryGetValue(ip,out var mac) && mac.Length != 0 && Deny(mac,host);
    }

    public bool Deny(string mac, string host)
    {
        lock (_gate) return _rules.Any(r => !r.Limited && r.AppliesTo(mac) && r.Matches(host));
    }

    public bool Interested(string host)
    {
        lock (_gate) return _rules.Any(r => r.Matches(host));
    }

    public bool Learn(string mac, string host, IEnumerable<IPAddress> addresses, long now)
    {
        bool block = false;
        lock (_gate)
        {
            foreach (var rule in _rules)
            {
                if (!rule.AppliesTo(mac) || !rule.Matches(host)) continue;
                block |= !rule.Limited;
                foreach (var ip in addresses.Where(AppDnsTracker.PublicDestination))
                {
                    var key = (rule.Id,mac,ip);
                    if (!_learned.ContainsKey(key))
                    {
                        if (_learned.Count >= 4096) continue;
                        _dirty = true;
                    }
                    _learned[key] = now + 180000;
                }
            }
        }
        return block;
    }

    private void Rebuild(long now)
    {
        _meters.Clear();
        _blocks.Clear();
        foreach (var rule in _rules)
        foreach (var mac in _owners.Values.Distinct().Where(m => m.Length != 0 && rule.AppliesTo(m)))
        {
            var servers = _resolved.GetValueOrDefault(rule.Domain) ?? [];
            var learned = _learned.Keys.Where(k => k.Id == rule.Id && k.Mac == mac).Select(k => k.Server);
            var key = (rule.Id,mac);
            if (!_budgets.TryGetValue(key, out var meter)) _budgets[key] = meter = new();
            meter.Down.Configure((long)(rule.Down * 125000), now);
            meter.Up.Configure((long)(rule.Up * 125000), now);
            foreach (var server in servers.Concat(learned).Where(AppDnsTracker.PublicDestination).Distinct())
            {
                if (rule.Limited)
                {
                    if (!_meters.TryGetValue((mac, server), out var list)) _meters[(mac,server)] = list = new();
                    list.Add(meter);
                }
                else AddFlows(_blocks, mac, server, true, true);
            }
        }
        _dirty = false;
    }

    private void AddFlows(HashSet<SiteFlow> result, string mac, IPAddress server, bool down, bool up)
    {
        foreach (var (client, owner) in _owners)
        {
            if (mac != owner || client.AddressFamily != server.AddressFamily) continue;
            if (down) result.Add(new(client,server,true));
            if (up) result.Add(new(client,server,false));
        }
    }

    public void Charge(string mac, ReadOnlySpan<byte> packet, bool download, int bytes, long now)
    {
        if (!Enabled || packet.Length < 20) return;
        bool v6 = packet[0] >> 4 == 6;
        if (v6 && packet.Length < 40) return;
        lock (_gate)
        {
            if (_meters.Count == 0) return;
            int size = v6 ? 16 : 4;
            var server = new IPAddress(packet.Slice((v6 ? 8 : 12) + (download ? 0 : size), size));
            if (!_meters.TryGetValue((mac,server), out var meters)) return;
            foreach (var meter in meters)
                (download ? meter.Down : meter.Up).Observe(now,bytes);
        }
    }

    public HashSet<SiteFlow> Snapshot(long now)
    {
        lock (_gate)
        {
            if (now >= _expire)
            {
                foreach (var key in _learned.Where(p => p.Value <= now).Select(p => p.Key).ToArray())
                    _dirty |= _learned.Remove(key);
                _expire = now + 1000;
            }
            if (_dirty) Rebuild(now);
            var result = new HashSet<SiteFlow>(_blocks);
            foreach (var (key, meters) in _meters)
            foreach (var meter in meters)
            {
                if (meter.Down.Blocked) meter.Down.Observe(now,0);
                if (meter.Up.Blocked) meter.Up.Observe(now,0);
                if (meter.Down.Blocked || meter.Up.Blocked)
                    AddFlows(result,key.Mac,key.Server,meter.Down.Blocked,meter.Up.Blocked);
            }
            return result;
        }
    }
}
