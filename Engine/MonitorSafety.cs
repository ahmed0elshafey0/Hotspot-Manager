namespace HotspotManager.Engine;

// One entry per accepted observation. Expiry and capacity eviction follow insertion order.
internal sealed class VisitWindow
{
    internal const int Capacity = 5000;
    private readonly HashSet<string> _keys = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<(string Key, long Tick)> _order = new();

    internal bool Accept(string key, long tick)
    {
        lock (_order)
        {
            while (_order.TryPeek(out var first) && tick - first.Tick >= 30_000)
                _keys.Remove(_order.Dequeue().Key);
            if (!_keys.Add(key)) return false;
            if (_order.Count == Capacity) _keys.Remove(_order.Dequeue().Key);
            _order.Enqueue((key, tick));
            return true;
        }
    }
}

// Timer callbacks can overlap when BFE takes longer than the polling interval.
internal sealed class MonitorTick
{
    private int _busy;
    internal void Run(Action update, Action<Exception> failed)
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0) return;
        try { update(); }
        catch (Exception error) { failed(error); }
        finally { Volatile.Write(ref _busy, 0); }
    }
}
