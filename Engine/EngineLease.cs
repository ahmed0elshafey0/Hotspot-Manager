namespace HotspotManager.Engine;

/// <summary>Machine-wide ownership for the desktop host and future service host.
/// Hold the handle for the host lifetime. No thread affinity or persistent lock file.</summary>
internal sealed class EngineLease : IDisposable
{
    private readonly Mutex _handle;
    private EngineLease(Mutex handle) => _handle = handle;

    internal static EngineLease? TryAcquire(string id = "RoutePilot.Engine.8D0B7AA0")
    {
        var handle = new Mutex(false, @"Global\" + id, out bool created);
        if (created) return new EngineLease(handle);
        handle.Dispose();
        return null;
    }

    public void Dispose() => _handle.Dispose();
}
