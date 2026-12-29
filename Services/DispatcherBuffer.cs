using System.Windows.Threading;

namespace HotspotManager.Services;

// Capture producers must never wait for a database write or enqueue an unbounded
// number of dispatcher operations. Drain a short batch, then yield to input.
internal sealed class DispatcherBuffer<T>(Dispatcher dispatcher, int capacity, Action<List<T>> consume, Action<Exception> failed)
{
    private readonly Queue<T> _items = new();
    private bool _scheduled, _closed;
    private long _skipped;
    internal long Skipped => Interlocked.Read(ref _skipped);

    internal void Post(T item)
    {
        lock (_items)
        {
            if (_closed) return;
            if (_items.Count >= capacity) { Interlocked.Increment(ref _skipped); return; }
            _items.Enqueue(item);
            if (_scheduled) return;
            _scheduled = true;
            dispatcher.InvokeAsync(Drain, DispatcherPriority.Background);
        }
    }

    private void Drain()
    {
        List<T> batch = new();
        lock (_items)
        {
            while (batch.Count < 32 && _items.TryDequeue(out var item)) batch.Add(item);
            _scheduled = _items.Count > 0 && !_closed;
            if (_scheduled) dispatcher.InvokeAsync(Drain, DispatcherPriority.Background);
        }
        if (batch.Count == 0) return;
        try { consume(batch); }
        catch (Exception ex) { failed(ex); }
    }

    internal void Close(bool flush)
    {
        dispatcher.VerifyAccess();
        lock (_items)
        {
            _closed = true;
            if (!flush) _items.Clear();
        }
        while (true)
        {
            lock (_items) if (_items.Count == 0) return;
            Drain();
        }
    }
}
