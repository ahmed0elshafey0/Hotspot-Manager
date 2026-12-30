namespace HotspotManager.Engine;

// Protected by the client's SampleGate. A drain may straddle the local calendar
// boundary, even when both sides are in the same UTC hour.
internal sealed class PendingTraffic
{
    private readonly List<(DateTimeOffset At, long Down, long Up)> _parts = [];
    public long Total { get; private set; }

    internal void Add(DateTimeOffset at, bool upload, int bytes)
    {
        var part = _parts.Count == 0 ? default : _parts[^1];
        if (_parts.Count == 0 || part.At.Date != at.Date ||
            part.At.UtcTicks / TimeSpan.TicksPerHour != at.UtcTicks / TimeSpan.TicksPerHour)
        {
            part = default;
            _parts.Add(part);
        }
        if (upload) part.Up += bytes;
        else part.Down += bytes;
        part.At = at;
        _parts[^1] = part;
        Total += bytes;
    }

    internal void Drain(List<TrafficSample> samples, string mac, string ip, double seconds)
    {
        if (_parts.Count == 0) samples.Add(new(mac, ip, mac, 0, 0, DateTimeOffset.Now, seconds));
        (long Down, long Up)? interval = _parts.Count > 1
            ? (_parts.Sum(p => p.Down), _parts.Sum(p => p.Up)) : null;
        foreach (var part in _parts)
            samples.Add(new(mac, ip, mac, part.Down, part.Up, part.At, seconds) { IntervalBytes=interval });
        Clear();
    }

    internal void Clear()
    {
        _parts.Clear();
        Total = 0;
    }
}
