using HotspotManager.Engine;

namespace HotspotManager.Services;

internal sealed class DashboardConflictException : InvalidOperationException
{
    internal DashboardConflictException() : base("The device or policy changed. Review the current values.") { }
}

// Accessed only on the desktop dispatcher. Capture editable state, excluding
// transient rates, byte counters and discovery updates. Replacing a snapshot
// (import, deletion followed by rediscovery) invalidates the previous identity.
internal sealed class DeviceEdits
{
    private sealed record Policy(DeviceTrafficSnapshot Device, string Alias, bool Allowed, bool Spent,
        double Down, double Up, long Limit, bool Limited, string Period, bool Rules, Guid? Group, string Unit, string? Cycle);
    private readonly Dictionary<string,(Policy State,Guid Token)> _versions = new(StringComparer.OrdinalIgnoreCase);

    internal Guid Version(DeviceTrafficSnapshot device, string alias, string period, bool rules, Guid? group,
        string unit = "MB", string? cycle = null)
    {
        var state = new Policy(device, alias, device.InternetEnabled, device.QuotaExceeded,
            device.DownloadLimitMbps, device.UploadLimitMbps, device.QuotaBytes, device.QuotaEnabled,
            period, rules, group, unit, cycle);
        if (!_versions.TryGetValue(device.DeviceKey, out var entry) || entry.State != state)
            _versions[device.DeviceKey] = entry = (state, Guid.NewGuid());
        return entry.Token;
    }

    internal void Invalidate(string mac) => _versions.Remove(mac);
    internal void Retain(IEnumerable<string> macs)
    {
        var known = macs.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var key in _versions.Keys.Where(k => !known.Contains(k)).ToArray()) _versions.Remove(key);
    }

    internal static void Require(Guid supplied, Guid current, bool editing)
    {
        if (editing || supplied == Guid.Empty || current != supplied) throw new DashboardConflictException();
    }
}
