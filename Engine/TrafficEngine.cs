using System.IO;
using System.Collections.Concurrent;

namespace HotspotManager.Engine;

/// <summary>
/// Platform-independent traffic/quota policy core.
/// It does not capture packets, create an access point, route/NAT traffic,
/// or block packets by itself. A Windows packet backend must feed samples
/// and apply the resulting block decisions.
/// </summary>
public sealed class TrafficEngine
{
    private readonly ConcurrentDictionary<string, DeviceTrafficSnapshot> _devices =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private readonly string _statePath;
    private readonly StateFile _file = new();
    private readonly StateFile _accessFile = new();
    private string AccessPath => _statePath + ".access.json";
    private bool _independentAccess;
    internal bool AccessLoadFailed { get; private set; }
    internal bool LoadFailed => _file.LoadFailed || AccessLoadFailed;
    internal bool AccessSaveFailed { get; private set; }
    private sealed class AccessList
    {
        public string[]? Allowed { get; init; }
    }
    private long _sessionTotalBytes;
    private long _lifetimeTotalBytes;
    private long _totalSessionQuotaBytes;
    private bool _totalQuotaEnabled;

    public event EventHandler<DeviceBlockRequestedEventArgs>? DeviceBlockRequested;
    public event EventHandler? TotalQuotaReached;

    public TrafficEngine(string? statePath = null)
    {
        _statePath = statePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HotspotManager", "engine-traffic-state.json");
        LoadPersistentState();
        LoadAccess();
    }

    public IReadOnlyCollection<DeviceTrafficSnapshot> Devices => _devices.Values.ToArray();
    public long SessionTotalBytes { get { lock (_gate) return _sessionTotalBytes; } }
    public long LifetimeTotalBytes { get { lock (_gate) return _lifetimeTotalBytes; } }
    public long TotalSessionQuotaBytes { get { lock (_gate) return _totalSessionQuotaBytes; } }
    public bool TotalQuotaEnabled { get { lock (_gate) return _totalQuotaEnabled; } }
    public bool TotalQuotaExceeded
    {
        get { lock (_gate) return _totalQuotaEnabled && _totalSessionQuotaBytes > 0 && _sessionTotalBytes >= _totalSessionQuotaBytes; }
    }

    public void SetTotalQuota(long bytes, bool enabled)
    {
        if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        lock (_gate)
        {
            _totalSessionQuotaBytes = bytes;
            _totalQuotaEnabled = enabled && bytes > 0;
            SavePersistentState();
        }
    }

    public DeviceTrafficSnapshot SetDeviceQuota(string deviceKey, long bytes, bool enabled)
    {
        if (string.IsNullOrWhiteSpace(deviceKey)) throw new ArgumentException("A device key is required.", nameof(deviceKey));
        if (bytes < 0) throw new ArgumentOutOfRangeException(nameof(bytes));
        var device = _devices.GetOrAdd(deviceKey, key => new DeviceTrafficSnapshot { DeviceKey = key });
        lock (_gate)
        {
            device.QuotaBytes = bytes;
            device.QuotaEnabled = enabled && bytes > 0;
            SavePersistentState();
        }
        return device;
    }

    public void SetDeviceQuotaUsedBytes(string deviceKey, long usedBytes, bool persist = true)
    {
        if (string.IsNullOrWhiteSpace(deviceKey)) throw new ArgumentException("A device key is required.", nameof(deviceKey));
        if (usedBytes < 0) throw new ArgumentOutOfRangeException(nameof(usedBytes));
        var device = _devices.GetOrAdd(deviceKey, key => new DeviceTrafficSnapshot { DeviceKey = key });
        lock (_gate)
        {
            device.QuotaUsedBytes = usedBytes;
            device.QuotaUsageInitialized = true;
            if (persist) SavePersistentState();
        }
    }

    /// <summary>Resets one device's session counters and optionally rearms the active quota cycle.</summary>
    public void ResetDeviceSession(string deviceKey, bool resetQuotaUsage = true)
    {
        if (string.IsNullOrWhiteSpace(deviceKey)) throw new ArgumentException("A device key is required.", nameof(deviceKey));
        if (!_devices.TryGetValue(deviceKey, out var device)) return;
        lock (_gate)
        {
            device.SessionReceivedBytes = 0;
            device.SessionSentBytes = 0;
            device.DownloadKbps = 0;
            device.UploadKbps = 0;
            if (resetQuotaUsage) device.QuotaUsedBytes = 0;
            device.QuotaUsageInitialized = true;
            SavePersistentState();
        }
    }

    public DeviceTrafficSnapshot SetDeviceBandwidth(string deviceKey, double downloadLimitMbps, double uploadLimitMbps)
    {
        if (string.IsNullOrWhiteSpace(deviceKey)) throw new ArgumentException("A device key is required.", nameof(deviceKey));
        if (!double.IsFinite(downloadLimitMbps) || downloadLimitMbps < 0 || downloadLimitMbps > 10000)
            throw new ArgumentOutOfRangeException(nameof(downloadLimitMbps), "Download limit must be between 0 and 10000 Mbps; zero means unlimited.");
        if (!double.IsFinite(uploadLimitMbps) || uploadLimitMbps < 0 || uploadLimitMbps > 10000)
            throw new ArgumentOutOfRangeException(nameof(uploadLimitMbps), "Upload limit must be between 0 and 10000 Mbps; zero means unlimited.");

        var device = _devices.GetOrAdd(deviceKey, key => new DeviceTrafficSnapshot { DeviceKey = key });
        lock (_gate)
        {
            device.DownloadLimitMbps = downloadLimitMbps;
            device.UploadLimitMbps = uploadLimitMbps;
            SavePersistentState();
        }
        return device;
    }

    // Discovery and usage must never turn a missing traffic row into a manual OFF.
    internal DeviceTrafficSnapshot EnsureDevice(string key) =>
        _devices.GetOrAdd(key, k => new DeviceTrafficSnapshot { DeviceKey = k });

    private void LoadAccess()
    {
        var list = _accessFile.Read<AccessList>(AccessPath, data =>
        {
            if (data.Allowed == null || data.Allowed.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("Invalid device access list.");
        });
        if (list.Allowed == null)
        {
            // Only an unmarked legacy snapshot can seed a missing access list.
            // A damaged or locked list must never resurrect an old approval.
            if (_accessFile.LoadFailed || _independentAccess)
            {
                AccessLoadFailed = true;
                _independentAccess = true;
                foreach (var device in _devices.Values) device.InternetEnabled = false;
                return;
            }
            if (!LoadFailed && _devices.Count > 0)
            {
                try { SaveAccess(); SavePersistentState(); }
                catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.Message); }
            }
            return;
        }

        var allowed = list.Allowed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var device in _devices.Values)
            device.InternetEnabled = allowed.Contains(device.DeviceKey);
        foreach (var key in allowed) EnsureDevice(key).InternetEnabled = true;
        var markSnapshot = !_independentAccess && !_file.LoadFailed && File.Exists(_statePath);
        _independentAccess = true;
        if (markSnapshot) SavePersistentState();
    }

    // Only policy edits, imports and deletions change this file. The traffic
    // snapshot remains a compatibility copy for upgrades and recovery.
    private void SaveAccess()
    {
        AccessSaveFailed = true;
        _accessFile.RequireWritable();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(AccessPath))!);
        var list = new AccessList { Allowed = _devices.Values.Where(d => d.InternetEnabled)
            .Select(d => d.DeviceKey).ToArray() };
        using (var stream = File.Create(AccessPath + ".tmp"))
        {
            System.Text.Json.JsonSerializer.Serialize(stream, list);
            stream.Flush(true);
        }
        File.Move(AccessPath + ".tmp", AccessPath, true);
        _independentAccess = true;
        AccessSaveFailed = false;
    }

    public void SetDeviceInternetEnabled(string deviceKey, bool enabled)
    {
        if (string.IsNullOrWhiteSpace(deviceKey)) throw new ArgumentException("A device key is required.", nameof(deviceKey));
        lock (_gate)
        {
            var device = EnsureDevice(deviceKey);
            var previous = device.InternetEnabled;
            device.InternetEnabled = enabled;
            try { SaveAccess(); }
            catch { device.InternetEnabled = previous; throw; }
            SavePersistentState();
        }
    }

    /// <summary>Starts a fresh app/hotspot session; lifetime counters are preserved.</summary>
    public void ResetQuotaUsage(IEnumerable<string> deviceKeys, bool persist = true)
    {
        lock (_gate)
        {
            foreach (var key in deviceKeys)
            {
                if (!_devices.TryGetValue(key, out var device)) continue;
                device.QuotaUsedBytes = 0;
                device.QuotaUsageInitialized = true;
            }
            if (persist) SavePersistentState();
        }
    }

    public void ResetLifetimeTotals()
    {
        lock (_gate)
        {
            var previous = _lifetimeTotalBytes;
            var devices = _devices.Values.Select(d=>(Item:d,d.LifetimeReceivedBytes,d.LifetimeSentBytes)).ToArray();
            try
            {
                _lifetimeTotalBytes = 0;
                foreach (var (device,_,_) in devices)
                    device.LifetimeReceivedBytes = device.LifetimeSentBytes = 0;
                SavePersistentState(strict:true);
            }
            catch
            {
                _lifetimeTotalBytes = previous;
                foreach (var (device,down,up) in devices)
                {
                    device.LifetimeReceivedBytes=down;
                    device.LifetimeSentBytes=up;
                }
                throw;
            }
        }
    }

    public void ResetSession()
    {
        lock (_gate)
        {
            _sessionTotalBytes = 0;
            foreach (var device in _devices.Values)
            {
                device.SessionReceivedBytes = 0;
                device.SessionSentBytes = 0;
                // Keep the user's manual ON/OFF preference; the packet backend re-arms session quotas.
            }
            SavePersistentState();
        }
    }

    /// <summary>
    /// Receives byte counts from a packet backend. Do not feed interface-wide
    /// counters here, or traffic will be attributed to the wrong device.
    /// </summary>
    public void ProcessSample(TrafficSample sample) => ProcessBatch(new[] { sample }, null);

    internal void ProcessBatch(IReadOnlyList<TrafficSample> samples, IReadOnlyDictionary<string, long>? quotaUsage, bool persist = true)
    {
        // A baseline represents usage before this batch, once per device, even
        // when several flows or a mixture of IPv4 and IPv6 report the same MAC.
        var initialized = quotaUsage != null && samples.Count > 1
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) : null;
        bool changed = false;
        foreach (var sample in samples)
        {
            if (string.IsNullOrWhiteSpace(sample.DeviceKey)) continue;
            long? baseline = quotaUsage != null && (initialized?.Add(sample.DeviceKey) ?? true)
                && quotaUsage.TryGetValue(sample.DeviceKey, out var used) ? used : null;
            ApplySample(sample, baseline);
            changed |= sample.BytesReceived > 0 || sample.BytesSent > 0;
        }
        if (changed && persist)
        {
            lock (_gate) SavePersistentState();
        }
    }

    private void ApplySample(TrafficSample sample, long? baseline)
    {
        if (string.IsNullOrWhiteSpace(sample.DeviceKey)) return;
        var received = Math.Max(0, sample.BytesReceived);
        var sent = Math.Max(0, sample.BytesSent);
        var device = _devices.GetOrAdd(sample.DeviceKey, key => new DeviceTrafficSnapshot { DeviceKey = key });
        bool deviceQuotaReachedNow = false;
        bool totalReachedNow = false;

        lock (_gate)
        {
            if (baseline.HasValue) device.QuotaUsedBytes = Math.Max(0, baseline.Value);
            var wasDeviceQuotaExceeded = device.QuotaExceeded;
            var wasTotalQuotaExceeded = _totalQuotaEnabled && _totalSessionQuotaBytes > 0 && _sessionTotalBytes >= _totalSessionQuotaBytes;
            device.IpAddress = sample.IpAddress ?? "";
            device.MacAddress = sample.MacAddress ?? "";
            device.SessionReceivedBytes = SaturatingAdd(device.SessionReceivedBytes, received);
            device.SessionSentBytes = SaturatingAdd(device.SessionSentBytes, sent);
            device.LifetimeReceivedBytes = SaturatingAdd(device.LifetimeReceivedBytes, received);
            device.LifetimeSentBytes = SaturatingAdd(device.LifetimeSentBytes, sent);
            device.QuotaUsedBytes = SaturatingAdd(device.QuotaUsedBytes, SaturatingAdd(received, sent));
            device.QuotaUsageInitialized = true;
            _sessionTotalBytes = SaturatingAdd(_sessionTotalBytes, SaturatingAdd(received, sent));
            _lifetimeTotalBytes = SaturatingAdd(_lifetimeTotalBytes, SaturatingAdd(received, sent));
            var seconds = double.IsFinite(sample.IntervalSeconds) ? Math.Max(sample.IntervalSeconds, 0.1) : 2.0;
            var (down, up) = sample.IntervalBytes ?? (received, sent);
            device.DownloadKbps = down * 8.0 / seconds / 1000.0;
            device.UploadKbps = up * 8.0 / seconds / 1000.0;
            deviceQuotaReachedNow = !wasDeviceQuotaExceeded && device.QuotaExceeded;
            var isTotalQuotaExceeded = _totalQuotaEnabled && _totalSessionQuotaBytes > 0 && _sessionTotalBytes >= _totalSessionQuotaBytes;
            totalReachedNow = !wasTotalQuotaExceeded && isTotalQuotaExceeded;
        }

        // These events notify the UI; enforcement is performed by the packet backend.
        if (deviceQuotaReachedNow)
            DeviceBlockRequested?.Invoke(this, new DeviceBlockRequestedEventArgs(device.DeviceKey, "Device quota reached"));
        if (totalReachedNow)
            TotalQuotaReached?.Invoke(this, EventArgs.Empty);
    }

    public DeviceTrafficSnapshot? GetDevice(string deviceKey) =>
        _devices.TryGetValue(deviceKey, out var device) ? device : null;

    /// <summary>Removes one device's saved metering/policy state while preserving global usage totals.</summary>
    public bool RemoveDevice(string deviceKey) => RemoveDevice(deviceKey, null);

    internal bool RemoveDevice(string deviceKey, Action? deleteRecord)
    {
        if (string.IsNullOrWhiteSpace(deviceKey)) return false;
        lock (_gate)
        {
            var removed = _devices.TryRemove(deviceKey, out var snapshot);
            if (!removed && deleteRecord == null) return false;
            CommitRemoval(snapshot == null ? [] : [snapshot], deleteRecord);
            return removed;
        }
    }

    /// <summary>Clears all device snapshots while preserving global lifetime usage and global quota settings.</summary>
    public void ClearDevices() => ClearDevices(null);

    internal void ClearDevices(Action? deleteRecords)
    {
        lock (_gate)
        {
            var original = _devices.Values.ToArray();
            _devices.Clear();
            CommitRemoval(original, deleteRecords);
        }
    }

    // Never discard history while an old approval could still be reloaded.
    // A failed database transaction keeps the original device policies intact.
    private void CommitRemoval(DeviceTrafficSnapshot[] removed, Action? deleteRecords)
    {
        var revoked = false;
        try
        {
            SaveAccess();
            revoked = true;
            deleteRecords?.Invoke();
        }
        catch
        {
            foreach (var device in removed) _devices[device.DeviceKey] = device;
            if (revoked) SaveAccess();
            throw;
        }
        SavePersistentState();
    }

    private static long SaturatingAdd(long a, long b) =>
        a > long.MaxValue - b ? long.MaxValue : a + b;

    private sealed class PersistentState
    {
        public bool IndependentAccess { get; set; }
        public long LifetimeTotalBytes { get; set; }
        public Dictionary<string, PersistentDevice> Devices { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class PersistentDevice
    {
        public long LifetimeReceivedBytes { get; set; }
        public long LifetimeSentBytes { get; set; }
        public long QuotaBytes { get; set; }
        public long QuotaUsedBytes { get; set; }
        public bool QuotaEnabled { get; set; }
        public bool InternetEnabled { get; set; }
        public double DownloadLimitMbps { get; set; }
        public double UploadLimitMbps { get; set; }
    }

    private void LoadPersistentState()
    {
        var state = _file.Read<PersistentState>(_statePath, data =>
        {
            if (data.Devices == null || data.Devices.Values.Any(device => device == null))
                throw new InvalidDataException("Invalid saved devices.");
        });
        _independentAccess = state.IndependentAccess;
        _lifetimeTotalBytes = Math.Max(0, state.LifetimeTotalBytes);
        foreach (var (key, saved) in state.Devices)
        {
            _devices[key] = new DeviceTrafficSnapshot
            {
                DeviceKey = key,
                LifetimeReceivedBytes = Math.Max(0, saved.LifetimeReceivedBytes),
                LifetimeSentBytes = Math.Max(0, saved.LifetimeSentBytes),
                QuotaBytes = Math.Max(0, saved.QuotaBytes),
                QuotaUsedBytes = Math.Max(0, saved.QuotaUsedBytes),
                QuotaUsageInitialized = false,
                QuotaEnabled = saved.QuotaEnabled,
                InternetEnabled = saved.InternetEnabled,
                DownloadLimitMbps = Math.Clamp(saved.DownloadLimitMbps, 0, 10000),
                UploadLimitMbps = Math.Clamp(saved.UploadLimitMbps, 0, 10000)
            };
        }
    }

    internal void MergeSnapshots(IEnumerable<DeviceTrafficSnapshot> changes, Action<Action> commit)
    {
        lock (_gate)
        {
            var original = _devices.ToArray();
            var total = _lifetimeTotalBytes;
            try
            {
                foreach (var snapshot in changes) _devices[snapshot.DeviceKey] = snapshot;
                _lifetimeTotalBytes = _devices.Values.Aggregate(0L, (sum, d) => SaturatingAdd(sum, d.LifetimeTotalBytes));
                commit(() => { SavePersistentState(true); SaveAccess(); });
            }
            catch
            {
                _devices.Clear();
                foreach (var pair in original) _devices[pair.Key] = pair.Value;
                _lifetimeTotalBytes = total;
                // DeviceImportJournal restores the exact previous files, including absent ones.
                throw;
            }
        }
    }

    internal void WriteMeterSnapshot(string path)
    {
        lock (_gate)
        {
            _file.RequireWritable();
            var state = new PersistentState
            {
                IndependentAccess = _independentAccess,
                LifetimeTotalBytes = _lifetimeTotalBytes,
                Devices = _devices.ToDictionary(
                    x => x.Key,
                    x => new PersistentDevice
                    {
                        LifetimeReceivedBytes = x.Value.LifetimeReceivedBytes,
                        LifetimeSentBytes = x.Value.LifetimeSentBytes,
                        QuotaBytes = x.Value.QuotaBytes,
                        QuotaUsedBytes = x.Value.QuotaUsedBytes,
                        QuotaEnabled = x.Value.QuotaEnabled,
                        InternetEnabled = x.Value.InternetEnabled,
                        DownloadLimitMbps = x.Value.DownloadLimitMbps,
                        UploadLimitMbps = x.Value.UploadLimitMbps
                    },
                    StringComparer.OrdinalIgnoreCase)
            };
            MeterCheckpoint.Write(path, System.Text.Json.JsonSerializer.Serialize(state, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
    }

    private void SavePersistentState(bool strict = false)
    {
        try
        {
            _file.RequireWritable();
            Directory.CreateDirectory(Path.GetDirectoryName(_statePath)!);
            MeterCheckpoint.Recover(Path.GetDirectoryName(_statePath)!);
            var tempPath = _statePath + ".tmp";
            WriteMeterSnapshot(tempPath);
            File.Move(tempPath, _statePath, true);
        }
        catch (Exception ex)
        {
            if (strict) throw;
            System.Diagnostics.Trace.TraceError($"Unable to save traffic state: {ex}");
        }
    }
}

public sealed class DeviceBlockRequestedEventArgs(string deviceKey, string reason) : EventArgs
{
    public string DeviceKey { get; } = deviceKey;
    public string Reason { get; } = reason;
}
