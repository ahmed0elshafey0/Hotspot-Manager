namespace HotspotManager.Engine;

// Compare elapsed UTC with uptime. A busy dispatcher or a suspended machine
// shouldn't be mistaken for a manual calendar change.
internal sealed class ClockChangeDetector(DateTime utc,long uptime)
{
    private DateTime _lastUtc=utc;
    private long _lastTick=uptime;

    internal bool Observe(DateTime current,long tick)
    {
        var drift=(current-_lastUtc).TotalMilliseconds-(tick-_lastTick);
        _lastUtc=current;
        _lastTick=tick;
        return Math.Abs(drift)>=30_000;
    }
}
