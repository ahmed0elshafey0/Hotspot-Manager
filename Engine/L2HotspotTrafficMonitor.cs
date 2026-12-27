using System.IO;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using SharpPcap;
using Timer = System.Threading.Timer;

namespace HotspotManager.Engine;

/// <summary>
/// Layer-2 hotspot client meter. Captures frames on the Windows Mobile Hotspot
/// virtual adapter (via Npcap) and attributes IPv4/IPv6 frames by client MAC.
/// Per-client blocking is enforced through Windows Filtering Platform MAC-frame
/// filters, not WinDivert's NETWORK_FORWARD layer (which is incompatible with
/// Windows NAT for reliable pre-NAT blocking).
/// </summary>
public sealed class L2HotspotTrafficMonitor : IDisposable
{
    private readonly ConcurrentDictionary<string, ClientRuntime> _runtimeByMac = new(StringComparer.OrdinalIgnoreCase);
    private ConcurrentDictionary<string, ClientRuntime> _activeByMac = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _policyGate = new();
    private readonly object _sampleGate = new();
    private ICaptureDevice? _device;
    private WfpMacBlockManager? _blocker;
    private int _interfaceIndex;
    private string _adapterName = "";
    private string? _failureMessage;
    private string? _enforcementError;
    private string? _approvalError;
    private long _sessionTotalBytes;
    private long _packetsSeen;
    private long _clientPacketsSeen;
    private long _downloadBytes;
    private long _uploadBytes;
    private long _blockedClientCount;
    private long _totalQuotaBytes;
    private int _totalQuotaEnabled;
    private int _totalQuotaEventRaised;
    private int _running;
    private volatile bool _stopRequested;
    private Timer? _bandwidthTimer;
    private readonly ConcurrentDictionary<string, long> _lastDomainReportedAtMs = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _websiteAddressesGate = new();
    private IPAddress[] _blockedWebsiteAddresses = Array.Empty<IPAddress>();

    public event EventHandler<DeviceQuotaExceededEventArgs>? DeviceQuotaReached;
    public event EventHandler<SiteVisitDetectedEventArgs>? SiteVisitDetected;
    public event EventHandler? TotalQuotaReached;

    public string? CaptureAdapterId { get; private set; }
    public bool IsRunning => Volatile.Read(ref _running) == 1;
    public string Status => !IsRunning
        ? $"L2 meter: OFF{(string.IsNullOrWhiteSpace(_failureMessage) ? "" : " — " + _failureMessage)}"
        : string.IsNullOrWhiteSpace(_enforcementError)
            ? $"L2 meter: RUNNING • {_adapterName} • WFP engine open (verify blocking)"
            : $"L2 meter: RUNNING • BLOCKING ERROR: {_enforcementError}";
    public string? FailureMessage => _failureMessage;
    public string? EnforcementError => _enforcementError;
    public long SessionTotalBytes => Interlocked.Read(ref _sessionTotalBytes);
    public long PacketsSeen => Interlocked.Read(ref _packetsSeen);
    public long ClientPacketsSeen => Interlocked.Read(ref _clientPacketsSeen);
    public long DownloadBytes => Interlocked.Read(ref _downloadBytes);
    public long UploadBytes => Interlocked.Read(ref _uploadBytes);
    public long BlockedClientCount => Interlocked.Read(ref _blockedClientCount);

    /// <summary>Updates best-effort IP destination blocks for traffic forwarded from hotspot clients.</summary>
    public void SetBlockedWebsiteAddresses(IEnumerable<IPAddress> addresses)
    {
        var normalized = addresses
            .Where(NetworkPolicy.Usable)
            .Distinct()
            .ToArray();
        lock (_websiteAddressesGate)
        {
            _blockedWebsiteAddresses = normalized;
            if (IsRunning && _blocker != null) _blocker.SetBlockedWebsiteAddresses(normalized);
        }
    }

    public void Start(string? preferredNetworkInterfaceId = null)
    {
        if (IsRunning) return;
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("The L2 monitor requires Windows.");
        if (!Environment.Is64BitProcess) throw new InvalidOperationException("Build and run Hotspot Manager as x64.");

        var (networkInterface, pcapDevice) = ResolveHotspotCaptureDevice(preferredNetworkInterfaceId);
        CaptureAdapterId = networkInterface.Id;
        _interfaceIndex = networkInterface.GetIPProperties().GetIPv4Properties()?.Index
            ?? throw new InvalidOperationException($"Windows did not provide an IPv4 interface index for '{networkInterface.Name}'.");
        _adapterName = $"{networkInterface.Name} (ifIndex {_interfaceIndex})";

        try
        {
            _blocker = new WfpMacBlockManager(_interfaceIndex);
            _blocker.Start();
            // Install a default-deny forwarding policy before capture starts. DHCP,
            // ARP and local router services do not traverse IPFORWARD.
            _blocker.EnableDefaultDenyForwarding();
            _approvalError = null;
            // Website policy failures must not tear down capture or the rate limiter.
            lock (_websiteAddressesGate)
                if (_blockedWebsiteAddresses.Length > 0) _blocker.SetBlockedWebsiteAddresses(_blockedWebsiteAddresses);
            _device = pcapDevice;
            _device.OnPacketArrival += Device_OnPacketArrival;
            _device.Open();
            _stopRequested = false;
            _device.StartCapture();
            _bandwidthTimer = new Timer(BandwidthTimerTick, null, 25, 25);
            Volatile.Write(ref _running, 1);
            _failureMessage = null;
            _enforcementError = null;
            ApplyAllPolicies();
        }
        catch
        {
            try { if (_device != null) { _device.OnPacketArrival -= Device_OnPacketArrival; _device.Dispose(); } } catch { }
            _device = null;
            try { _blocker?.Dispose(); } catch { }
            _blocker = null;
            Volatile.Write(ref _running, 0);
            throw;
        }
    }

    public void SetClients(IEnumerable<HotspotClientAddresses> clients)
    {
        var active = new ConcurrentDictionary<string, ClientRuntime>(StringComparer.OrdinalIgnoreCase);
        foreach (var client in clients)
        {
            if (string.IsNullOrWhiteSpace(client.MacAddress) || !TryNormalizeMac(client.MacAddress, out var mac)) continue;
            var runtime = _runtimeByMac.GetOrAdd(mac, key => new ClientRuntime(key));
            runtime.LastKnownIp = client.IpAddresses?.FirstOrDefault(ip => IPAddress.TryParse(ip, out _)) ?? runtime.LastKnownIp;
            active[mac] = runtime;
        }
        Volatile.Write(ref _activeByMac, active);
        ApplyAllPolicies();
    }

    public void UpdateForwardingApproval(IEnumerable<IPAddress> approvedAddresses)
    {
        if (!IsRunning || _blocker == null) return;
        lock (_policyGate)
        {
            try
            {
                _blocker.SetApprovedForwardingSources(approvedAddresses);
                _approvalError = null;
            }
            catch (Exception ex) { _approvalError = "Forwarding approval: " + ex.Message; }
            RefreshEnforcementError();
        }
    }

    public void SetDevicePolicy(string macAddress, bool internetEnabled, long quotaBytes, bool quotaEnabled, double downloadLimitMbps = 0, double uploadLimitMbps = 0, long quotaPeriodUsedBytes = -1)
    {
        if (!TryNormalizeMac(macAddress, out var mac)) return;
        var runtime = _runtimeByMac.GetOrAdd(mac, key => new ClientRuntime(key));
        Volatile.Write(ref runtime.InternetEnabled, internetEnabled ? 1 : 0);
        Interlocked.Exchange(ref runtime.QuotaBytes, Math.Max(0, quotaBytes));
        Volatile.Write(ref runtime.QuotaEnabled, quotaEnabled && quotaBytes > 0 ? 1 : 0);
        // Initialize the active cycle counter once per runtime. Do not overwrite it on every
        // policy sync, because packets may arrive between UI sample drains.
        if (quotaPeriodUsedBytes >= 0 && Interlocked.CompareExchange(ref runtime.QuotaUsageInitialized, 1, 0) == 0)
            Interlocked.Exchange(ref runtime.QuotaPeriodUsedBytes, quotaPeriodUsedBytes);
        var newDownloadLimit = RateToBytesPerSecond(downloadLimitMbps);
        var newUploadLimit = RateToBytesPerSecond(uploadLimitMbps);
        lock (runtime.BandwidthGate)
        {
            var now = Environment.TickCount64;
            runtime.Down.Configure(newDownloadLimit, now);
            runtime.Up.Configure(newUploadLimit, now);
            Interlocked.Exchange(ref runtime.DownloadLimitBytesPerSecond, newDownloadLimit);
            Interlocked.Exchange(ref runtime.UploadLimitBytesPerSecond, newUploadLimit);
            Volatile.Write(ref runtime.DownloadRateBlocked, runtime.Down.Blocked ? 1 : 0);
            Volatile.Write(ref runtime.UploadRateBlocked, runtime.Up.Blocked ? 1 : 0);
        }
        Interlocked.Exchange(ref runtime.QuotaNotified, 0);
        Volatile.Write(ref runtime.PolicyAttemptFailed, 0); // retry a previous WFP failure after an explicit policy sync
        ApplyPolicy(runtime);
    }

    public void SetTotalQuota(long quotaBytes, bool enabled)
    {
        Interlocked.Exchange(ref _totalQuotaBytes, Math.Max(0, quotaBytes));
        Volatile.Write(ref _totalQuotaEnabled, enabled && quotaBytes > 0 ? 1 : 0);
        if (IsTotalQuotaExceeded())
            EnforceTotalQuota();
        else
        {
            Interlocked.Exchange(ref _totalQuotaEventRaised, 0);
            ApplyAllPolicies();
        }
    }

    /// <summary>Reset a single client's session display and rearm its current quota cycle.</summary>
    public void ResetDeviceUsageCounters(string macAddress, bool resetQuotaUsage = true)
    {
        if (!TryNormalizeMac(macAddress, out var mac) || !_runtimeByMac.TryGetValue(mac, out var runtime)) return;
        Interlocked.Exchange(ref runtime.SessionReceivedBytes, 0);
        Interlocked.Exchange(ref runtime.SessionSentBytes, 0);
        Interlocked.Exchange(ref runtime.SessionUsedBytes, 0);
        Interlocked.Exchange(ref runtime.PendingReceivedBytes, 0);
        Interlocked.Exchange(ref runtime.PendingSentBytes, 0);
        if (resetQuotaUsage) Interlocked.Exchange(ref runtime.QuotaPeriodUsedBytes, 0);
        Interlocked.Exchange(ref runtime.QuotaNotified, 0);
        ApplyPolicy(runtime);
    }

    /// <summary>Reset only the quota-cycle counter after a daily/weekly/monthly rollover.</summary>
    public void ResetDeviceQuotaUsage(string macAddress)
    {
        if (!TryNormalizeMac(macAddress, out var mac) || !_runtimeByMac.TryGetValue(mac, out var runtime)) return;
        Interlocked.Exchange(ref runtime.QuotaPeriodUsedBytes, 0);
        Interlocked.Exchange(ref runtime.QuotaNotified, 0);
        ApplyPolicy(runtime);
    }

    public void ResetSession()
    {
        Interlocked.Exchange(ref _sessionTotalBytes, 0);
        Interlocked.Exchange(ref _downloadBytes, 0);
        Interlocked.Exchange(ref _uploadBytes, 0);
        Interlocked.Exchange(ref _totalQuotaEventRaised, 0);
        foreach (var runtime in _runtimeByMac.Values)
        {
            Interlocked.Exchange(ref runtime.SessionReceivedBytes, 0);
            Interlocked.Exchange(ref runtime.SessionSentBytes, 0);
            Interlocked.Exchange(ref runtime.SessionUsedBytes, 0);
            Interlocked.Exchange(ref runtime.PendingReceivedBytes, 0);
            Interlocked.Exchange(ref runtime.PendingSentBytes, 0);
            Interlocked.Exchange(ref runtime.QuotaNotified, 0);
        }
        ApplyAllPolicies();
    }

    public IReadOnlyList<TrafficSample> DrainSamples(double intervalSeconds)
    {
        intervalSeconds = Math.Clamp(intervalSeconds, 0.1, 60.0);
        var samples = new List<TrafficSample>();
        foreach (var runtime in _runtimeByMac.Values)
        {
            var received = Interlocked.Exchange(ref runtime.PendingReceivedBytes, 0);
            var sent = Interlocked.Exchange(ref runtime.PendingSentBytes, 0);
            samples.Add(new TrafficSample(runtime.MacAddress, runtime.LastKnownIp, runtime.MacAddress,
                received, sent, DateTimeOffset.UtcNow, intervalSeconds));
        }
        return samples;
    }

    private void Device_OnPacketArrival(object sender, PacketCapture capture)
    {
        if (_stopRequested) return;
        try
        {
            var raw = capture.GetPacket();
            var data = raw.Data;
            if (data == null || data.Length < 14) return;
            Interlocked.Increment(ref _packetsSeen);

            // This is a layer-2 capture. Check EtherType, allowing one or more VLAN tags.
            var offset = 12;
            ushort etherType = ReadU16(data, offset);
            while ((etherType == 0x8100 || etherType == 0x88A8 || etherType == 0x9100) && data.Length >= offset + 6)
            {
                offset += 4;
                etherType = ReadU16(data, offset);
            }
            if (etherType != 0x0800 && etherType != 0x86DD) return;

            var sourceMac = FormatMac(data, 6);
            var destinationMac = FormatMac(data, 0);
            var active = Volatile.Read(ref _activeByMac);
            var sourceIsClient = active.TryGetValue(sourceMac, out var sourceRuntime);
            var destinationIsClient = active.TryGetValue(destinationMac, out var destinationRuntime);
            if (sourceIsClient && destinationIsClient) return; // avoid charging hotspot-local client-to-client frames
            var runtime = sourceIsClient ? sourceRuntime : destinationIsClient ? destinationRuntime : null;
            if (runtime == null) return;
            Interlocked.Increment(ref _clientPacketsSeen);

            if (ShouldBlock(runtime))
            {
                // A successful block is already installed in WFP; do not call the WFP API
                // for every subsequent packet. Retry failures on the regular policy sync.
                if (!runtime.IsBlocked && Volatile.Read(ref runtime.PolicyAttemptFailed) == 0)
                    ApplyPolicy(runtime);
                return;
            }

            // Per-client bandwidth is enforced with short directional WFP policer windows.
            // These are packet-drop limits (not queue-based shaping), so some protocols may retransmit.
            var packetBytes = data.Length;
            var isUpload = sourceIsClient;
            if (IsRateBlocked(runtime, isUpload, packetBytes)) return;

            // Best-effort domain reporting: only plaintext DNS queries visible in captured client frames.
            // HTTPS URLs, DoH/DoT and domains cached by the device cannot be reliably observed here.
            if (sourceIsClient && TryReadDnsQueryDomain(data, offset + 2, out var queriedDomain) && ShouldReportDomain(sourceMac, queriedDomain))
                SiteVisitDetected?.Invoke(this, new SiteVisitDetectedEventArgs(sourceMac, runtime.LastKnownIp, queriedDomain, DateTime.UtcNow));

            if (sourceIsClient)
            {
                Interlocked.Add(ref runtime.SessionSentBytes, packetBytes);
                Interlocked.Add(ref runtime.SessionUsedBytes, packetBytes);
                Interlocked.Add(ref runtime.QuotaPeriodUsedBytes, packetBytes);
                Interlocked.Add(ref runtime.PendingSentBytes, packetBytes);
                Interlocked.Add(ref _uploadBytes, packetBytes);
            }
            else
            {
                Interlocked.Add(ref runtime.SessionReceivedBytes, packetBytes);
                Interlocked.Add(ref runtime.SessionUsedBytes, packetBytes);
                Interlocked.Add(ref runtime.QuotaPeriodUsedBytes, packetBytes);
                Interlocked.Add(ref runtime.PendingReceivedBytes, packetBytes);
                Interlocked.Add(ref _downloadBytes, packetBytes);
            }
            Interlocked.Add(ref _sessionTotalBytes, packetBytes);

            if (IsTotalQuotaExceeded())
            {
                EnforceTotalQuota();
                return;
            }
            if (IsDeviceQuotaExceeded(runtime))
            {
                ApplyPolicy(runtime);
                if (Interlocked.Exchange(ref runtime.QuotaNotified, 1) == 0)
                    DeviceQuotaReached?.Invoke(this, new DeviceQuotaExceededEventArgs(runtime.MacAddress, runtime.LastKnownIp));
            }
        }
        catch (Exception ex)
        {
            _enforcementError = "capture/policy exception: " + ex.Message;
        }
    }

    private void EnforceTotalQuota()
    {
        ApplyAllPolicies();
        if (Interlocked.Exchange(ref _totalQuotaEventRaised, 1) == 0)
            TotalQuotaReached?.Invoke(this, EventArgs.Empty);
    }

    private bool IsTotalQuotaExceeded() =>
        Volatile.Read(ref _totalQuotaEnabled) == 1 && Interlocked.Read(ref _totalQuotaBytes) > 0 &&
        Interlocked.Read(ref _sessionTotalBytes) >= Interlocked.Read(ref _totalQuotaBytes);

    private static bool IsDeviceQuotaExceeded(ClientRuntime runtime) =>
        Volatile.Read(ref runtime.QuotaEnabled) == 1 && Interlocked.Read(ref runtime.QuotaBytes) > 0 &&
        Interlocked.Read(ref runtime.QuotaPeriodUsedBytes) >= Interlocked.Read(ref runtime.QuotaBytes);

    private bool ShouldBlock(ClientRuntime runtime) =>
        Volatile.Read(ref runtime.InternetEnabled) == 0 || IsDeviceQuotaExceeded(runtime) || IsTotalQuotaExceeded();

    private void ApplyAllPolicies()
    {
        if (_blocker == null) return;
        foreach (var runtime in _runtimeByMac.Values) ApplyPolicy(runtime);
    }

    private void ApplyPolicy(ClientRuntime runtime)
    {
        var blocker = _blocker;
        if (blocker == null) return;
        lock (_policyGate)
        {
            var shouldBlock = ShouldBlock(runtime);
            var blockInbound = shouldBlock || Volatile.Read(ref runtime.UploadRateBlocked) == 1;
            var blockOutbound = shouldBlock || Volatile.Read(ref runtime.DownloadRateBlocked) == 1;
            try
            {
                blocker.SetBlocked(runtime.MacAddress, blockInbound, blockOutbound);
                runtime.IsBlocked = shouldBlock;
                runtime.PolicyError = null;
                Volatile.Write(ref runtime.PolicyAttemptFailed, 0);
                RefreshEnforcementError();
                Interlocked.Exchange(ref _blockedClientCount, Volatile.Read(ref _activeByMac).Values.LongCount(r => r.IsBlocked));
            }
            catch (Exception ex)
            {
                Volatile.Write(ref runtime.PolicyAttemptFailed, 1);
                runtime.PolicyError = ex.Message;
                RefreshEnforcementError();
            }
        }
    }

    private static long RateToBytesPerSecond(double mbps)
    {
        if (!double.IsFinite(mbps) || mbps <= 0) return 0;
        return (long)Math.Clamp(mbps * 1_000_000d / 8d, 1d, long.MaxValue / 4d);
    }

    private bool IsRateBlocked(ClientRuntime runtime, bool isUpload, int packetBytes)
    {
        if ((isUpload ? Interlocked.Read(ref runtime.UploadLimitBytesPerSecond)
                      : Interlocked.Read(ref runtime.DownloadLimitBytesPerSecond)) == 0) return false;
        bool changed, skip;
        lock (runtime.BandwidthGate)
        {
            var budget = isUpload ? runtime.Up : runtime.Down;
            var previous = budget.Blocked;
            skip = budget.Observe(Environment.TickCount64, packetBytes);
            changed = previous != budget.Blocked;
            if (isUpload) Volatile.Write(ref runtime.UploadRateBlocked, budget.Blocked ? 1 : 0);
            else Volatile.Write(ref runtime.DownloadRateBlocked, budget.Blocked ? 1 : 0);
        }
        if (changed) ApplyPolicy(runtime);
        return skip && Volatile.Read(ref runtime.PolicyAttemptFailed) == 0;
    }

    private void BandwidthTimerTick(object? state)
    {
        if (_stopRequested || !IsRunning) return;
        foreach (var entry in _runtimeByMac)
        {
            var runtime = entry.Value;
            if (Volatile.Read(ref runtime.DownloadRateBlocked) == 0 &&
                Volatile.Read(ref runtime.UploadRateBlocked) == 0) continue;
            bool changed;
            lock (runtime.BandwidthGate)
            {
                var now = Environment.TickCount64;
                var down = runtime.Down.Blocked;
                var up = runtime.Up.Blocked;
                runtime.Down.Observe(now, 0);
                runtime.Up.Observe(now, 0);
                changed = down != runtime.Down.Blocked || up != runtime.Up.Blocked;
                Volatile.Write(ref runtime.DownloadRateBlocked, runtime.Down.Blocked ? 1 : 0);
                Volatile.Write(ref runtime.UploadRateBlocked, runtime.Up.Blocked ? 1 : 0);
            }
            if (changed) ApplyPolicy(runtime);
        }
    }

    private void RefreshEnforcementError()
    {
        _enforcementError = _approvalError ?? _runtimeByMac.Values
            .Select(r => r.PolicyError)
            .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));
    }

    private static (NetworkInterface Adapter, ICaptureDevice Device) ResolveHotspotCaptureDevice(string? preferredNetworkInterfaceId = null)
    {
        // Npcap can be installed in native mode under System32\Npcap. Add that
        // directory explicitly before SharpPcap first resolves wpcap.dll/Packet.dll.
        // This matters when Npcap and older WinPcap-compatible DLLs coexist.
        PrepareNpcapDllSearchPath();

        CaptureDeviceList devices;
        try { devices = CaptureDeviceList.Instance; }
        catch (Exception ex)
        {
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var npc = Path.Combine(windows, "System32", "Npcap");
            var system32 = Path.Combine(windows, "System32");
            var diagnostics = $"Details: {DescribeException(ex)}\n" +
                $"Npcap folder wpcap.dll: {File.Exists(Path.Combine(npc, "wpcap.dll"))}\n" +
                $"Npcap folder Packet.dll: {File.Exists(Path.Combine(npc, "Packet.dll"))}\n" +
                $"System32 wpcap.dll: {File.Exists(Path.Combine(system32, "wpcap.dll"))}\n" +
                $"System32 Packet.dll: {File.Exists(Path.Combine(system32, "Packet.dll"))}\n" +
                "Check that the official Npcap installation completed and that its packet-capture service is installed/running.";
            throw new InvalidOperationException("SharpPcap could not load or initialize the Npcap runtime.\n" + diagnostics, ex);
        }
        if (devices.Count == 0)
            throw new InvalidOperationException("Npcap loaded, but it enumerated zero capture adapters. Verify the Npcap service and run Hotspot Manager as Administrator.");

        // Ethernet ICS mode supplies an explicit private/output adapter ID. In that mode
        // the target may be a normal Ethernet NIC rather than the Wi-Fi Direct hotspot NIC.
        if (!string.IsNullOrWhiteSpace(preferredNetworkInterfaceId))
        {
            var requestedGuid = ExtractGuid(preferredNetworkInterfaceId);
            var requestedAdapter = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
                string.Equals(ExtractGuid(n.Id), requestedGuid, StringComparison.OrdinalIgnoreCase));
            if (requestedAdapter == null)
                throw new InvalidOperationException($"The selected ICS target adapter '{preferredNetworkInterfaceId}' is no longer available.");
            if (requestedAdapter.OperationalStatus != OperationalStatus.Up)
                throw new InvalidOperationException($"The selected ICS target adapter '{requestedAdapter.Name}' is not Up. Connect the Ethernet cable and enable the adapter, then retry.");
            if (!requestedAdapter.GetIPProperties().UnicastAddresses.Any(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork))
                throw new InvalidOperationException($"The selected ICS target adapter '{requestedAdapter.Name}' has no IPv4 address yet. Wait for Windows ICS to configure it, refresh adapters, and retry.");
            var requestedDevice = devices.FirstOrDefault(d => !string.IsNullOrWhiteSpace(requestedGuid) &&
                string.Equals(ExtractGuid(d.Name), requestedGuid, StringComparison.OrdinalIgnoreCase));
            if (requestedDevice == null)
                throw new InvalidOperationException($"Npcap did not expose a capture device for target adapter '{requestedAdapter.Name}'. Verify Npcap is installed and restart the app as Administrator.");
            return (requestedAdapter, requestedDevice);
        }

        var scored = new List<(NetworkInterface Adapter, int Score)>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var ips = nic.GetIPProperties().UnicastAddresses.Select(x => x.Address.ToString()).ToArray();
            var text = (nic.Name + " " + nic.Description).ToLowerInvariant();
            var score = 0;
            if (ips.Contains("192.168.137.1", StringComparer.OrdinalIgnoreCase)) score += 120;
            if (text.Contains("wi-fi direct") || text.Contains("wifi direct")) score += 90;
            if (nic.Name.StartsWith("Local Area Connection*", StringComparison.OrdinalIgnoreCase)) score += 70;
            // A normal physical adapter is deliberately not used as a fallback: metering it would charge unrelated traffic.
            if (score > 0) scored.Add((nic, score));
        }

        foreach (var candidate in scored.OrderByDescending(x => x.Score))
        {
            var id = ExtractGuid(candidate.Adapter.Id);
            var device = devices.FirstOrDefault(d => !string.IsNullOrWhiteSpace(id) &&
                string.Equals(ExtractGuid(d.Name), id, StringComparison.OrdinalIgnoreCase));
            if (device != null) return (candidate.Adapter, device);
        }
        throw new InvalidOperationException("Could not match the Windows Mobile Hotspot virtual adapter to an Npcap capture device. Start Windows Mobile Hotspot first, then retry. The meter intentionally will not capture a physical adapter because that would count unrelated traffic.");
    }

    private static void PrepareNpcapDllSearchPath()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var npc = Path.Combine(windows, "System32", "Npcap");
        if (!File.Exists(Path.Combine(npc, "wpcap.dll"))) return;

        // SetDllDirectory influences native DLL resolution for this process only.
        // Ignore failure here; the regular loader path may still be correct and the
        // expanded exception below will disclose the actual load failure.
        _ = NpcapNative.SetDllDirectory(npc);

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var hasPath = path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(part => string.Equals(part.Trim().Trim('"'), npc, StringComparison.OrdinalIgnoreCase));
        if (!hasPath)
            Environment.SetEnvironmentVariable("PATH", npc + Path.PathSeparator + path);
    }

    private static string DescribeException(Exception exception)
    {
        var parts = new List<string>();
        for (var current = exception; current != null; current = current.InnerException)
            parts.Add(current.GetType().Name + ": " + current.Message);
        return string.Join(" --> ", parts);
    }

    private static class NpcapNative
    {
        [DllImport("kernel32.dll", EntryPoint = "SetDllDirectoryW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetDllDirectory(string pathName);
    }

    private static string ExtractGuid(string value)
    {
        var match = System.Text.RegularExpressions.Regex.Match(value ?? "", @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
        return match.Success ? match.Value.ToUpperInvariant() : "";
    }

    private bool ShouldReportDomain(string mac, string domain)
    {
        var key = mac + "|" + domain;
        var now = Environment.TickCount64;
        var previous = _lastDomainReportedAtMs.GetOrAdd(key, 0);
        if (previous != 0 && now - previous < 30_000) return false;
        _lastDomainReportedAtMs[key] = now;
        if (_lastDomainReportedAtMs.Count > 5000)
        {
            foreach (var item in _lastDomainReportedAtMs)
                if (now - item.Value > 300_000) _lastDomainReportedAtMs.TryRemove(item.Key, out _);
        }
        return true;
    }

    private static bool TryReadDnsQueryDomain(byte[] frame, int networkOffset, out string domain)
    {
        domain = "";
        try
        {
            if (networkOffset < 0 || frame.Length < networkOffset + 20) return false;
            var version = frame[networkOffset] >> 4;
            int udpOffset;
            if (version == 4)
            {
                var headerLength = (frame[networkOffset] & 0x0F) * 4;
                if (headerLength < 20 || frame.Length < networkOffset + headerLength + 8 || frame[networkOffset + 9] != 17) return false;
                udpOffset = networkOffset + headerLength;
            }
            else if (version == 6)
            {
                // Handles ordinary IPv6 packets with UDP directly after the fixed header.
                // Extension-header chains are deliberately ignored rather than guessed.
                if (frame.Length < networkOffset + 48 || frame[networkOffset + 6] != 17) return false;
                udpOffset = networkOffset + 40;
            }
            else return false;

            var sourcePort = ReadU16(frame, udpOffset);
            var destinationPort = ReadU16(frame, udpOffset + 2);
            if (destinationPort != 53 || sourcePort == 53) return false;
            var dnsOffset = udpOffset + 8;
            if (frame.Length < dnsOffset + 17) return false;
            var flags = ReadU16(frame, dnsOffset + 2);
            if ((flags & 0x8000) != 0) return false; // response, not query
            var questionCount = ReadU16(frame, dnsOffset + 4);
            if (questionCount == 0) return false;

            var pos = dnsOffset + 12;
            var labels = new List<string>();
            var totalLength = 0;
            while (pos < frame.Length)
            {
                var labelLength = frame[pos++];
                if (labelLength == 0) break;
                if ((labelLength & 0xC0) != 0 || labelLength > 63 || pos + labelLength > frame.Length) return false;
                var label = System.Text.Encoding.ASCII.GetString(frame, pos, labelLength);
                if (label.Any(c => !(char.IsLetterOrDigit(c) || c == '-'))) return false;
                labels.Add(label);
                totalLength += labelLength + 1;
                pos += labelLength;
                if (totalLength > 253 || labels.Count > 32) return false;
            }
            if (labels.Count < 2 || pos + 4 > frame.Length) return false;
            var candidate = string.Join(".", labels).TrimEnd('.').ToLowerInvariant();
            if (candidate.Length > 253 || candidate.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
                candidate.EndsWith(".lan", StringComparison.OrdinalIgnoreCase) ||
                candidate.EndsWith(".arpa", StringComparison.OrdinalIgnoreCase)) return false;
            domain = candidate;
            return true;
        }
        catch { return false; }
    }

    private static ushort ReadU16(byte[] data, int offset) => (ushort)((data[offset] << 8) | data[offset + 1]);
    private static string FormatMac(byte[] data, int start) =>
        $"{data[start]:X2}:{data[start + 1]:X2}:{data[start + 2]:X2}:{data[start + 3]:X2}:{data[start + 4]:X2}:{data[start + 5]:X2}";

    private static bool TryNormalizeMac(string? value, out string mac)
    {
        mac = "";
        if (string.IsNullOrWhiteSpace(value)) return false;
        var digits = new string(value.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        if (digits.Length != 12) return false;
        mac = string.Join(":", Enumerable.Range(0, 6).Select(i => digits.Substring(i * 2, 2)));
        return true;
    }

    public void Stop()
    {
        _stopRequested = true;
        try { _bandwidthTimer?.Dispose(); } catch { }
        _bandwidthTimer = null;
        if (_device != null)
        {
            try { _device.StopCapture(); } catch { }
            try { _device.OnPacketArrival -= Device_OnPacketArrival; } catch { }
            try { _device.Dispose(); } catch { }
        }
        _device = null;
        try { _blocker?.Dispose(); } catch { }
        _blocker = null;
        Volatile.Write(ref _running, 0);
    }

    public void Dispose() => Stop();

    private sealed class ClientRuntime(string macAddress)
    {
        public string MacAddress { get; } = macAddress;
        public string LastKnownIp = "";
        public int InternetEnabled;
        public int QuotaEnabled;
        public long QuotaBytes;
        public int QuotaNotified;
        public long DownloadLimitBytesPerSecond;
        public long UploadLimitBytesPerSecond;
        public readonly object BandwidthGate = new();
        public readonly RateBudget Down = new();
        public readonly RateBudget Up = new();
        public int DownloadRateBlocked;
        public int UploadRateBlocked;
        public long SessionReceivedBytes;
        public long SessionSentBytes;
        public long SessionUsedBytes;
        public long QuotaPeriodUsedBytes;
        public int QuotaUsageInitialized;
        public long PendingReceivedBytes;
        public long PendingSentBytes;
        public volatile bool IsBlocked;
        public int PolicyAttemptFailed;
        public string? PolicyError;
    }
}

public sealed record HotspotClientAddresses(string MacAddress, IReadOnlyList<string> IpAddresses);
public sealed class DeviceQuotaExceededEventArgs(string macAddress, string ipAddress) : EventArgs
{
    public string MacAddress { get; } = macAddress;
    public string IpAddress { get; } = ipAddress;
}

/// <summary>Creates temporary, interface-scoped WFP block filters for a client MAC.
/// Filters live only for this app's dynamic WFP session and vanish when it exits.</summary>
internal sealed class WfpMacBlockManager : IDisposable
{
    private readonly uint _interfaceIndex;
    private readonly Dictionary<string, List<ulong>> _filterIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ulong> _websiteFilterIds = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<IPAddress, ulong> _approvedSourceFilterIds = new();
    private bool _defaultDenyForwarding;
    private readonly object _gate = new();
    private IntPtr _engine;
    private bool _started;

    private static readonly Guid InboundEthernetLayer = new("effb7edb-0055-4f9a-a231-4ff8131ad191");
    private static readonly Guid OutboundEthernetLayer = new("694673bc-d6db-4870-adee-0acdbdb7f4b2");
    private static readonly Guid MacRemoteAddressCondition = new("408f2ed4-3a70-4b4d-92a6-415ac20e2f12"); // FWPM_CONDITION_MAC_REMOTE_ADDRESS
    private static readonly Guid InterfaceIndexCondition = new("667fd755-d695-434a-8af5-d3835a1259bc");
    private static readonly Guid IpForwardV6Layer = new("7b964818-19c7-493a-b71f-832c3684d28c");
    private static readonly Guid IpForwardV4Layer = new("a82acc24-4ee1-4ee1-b465-fd1d25cb10a4"); // FWPM_LAYER_IPFORWARD_V4
    private static readonly Guid SourceAddressCondition = new("ae96897e-2e94-4bc9-b313-b27ee80e574d");
    private static readonly Guid DestinationAddressCondition = new("2d79133b-b390-45c6-8699-acaceaafed33"); // FWPM_CONDITION_IP_DESTINATION_ADDRESS
    private static readonly Guid SourceInterfaceIndexCondition = new("2311334d-c92d-45bf-9496-edf447820e2d"); // FWPM_CONDITION_SOURCE_INTERFACE_INDEX
    // WFP sublayer keys must be unique across concurrently running instances.
    private readonly Guid _sublayerKey = Guid.NewGuid();

    public WfpMacBlockManager(int interfaceIndex) => _interfaceIndex = checked((uint)interfaceIndex);

    public void Start()
    {
        if (_started) return;
        var session = new FwpmSession0 { Flags = 0x00000001 }; // FWPM_SESSION_FLAG_DYNAMIC
        var status = Native.FwpmEngineOpen0(null, 10, IntPtr.Zero, ref session, out _engine); // RPC_C_AUTHN_WINNT
        if (status != 0) throw new Win32Exception(unchecked((int)status), "Could not open the Windows Filtering Platform engine.");

        var name = Marshal.StringToHGlobalUni("Hotspot Manager temporary MAC sublayer");
        var description = Marshal.StringToHGlobalUni("Temporary per-client Internet control for the active Windows hotspot");
        try
        {
            var sublayer = new FwpmSubLayer0
            {
                SubLayerKey = _sublayerKey,
                DisplayData = new FwpmDisplayData0 { Name = name, Description = description },
                Weight = ushort.MaxValue
            };
            status = Native.FwpmSubLayerAdd0(_engine, ref sublayer, IntPtr.Zero);
            if (status != 0)
                throw new Win32Exception(unchecked((int)status), "Could not register the WFP block-filter sublayer.");
            _started = true;
        }
        catch
        {
            try { Native.FwpmEngineClose0(_engine); } catch { }
            _engine = IntPtr.Zero;
            throw;
        }
        finally
        {
            Marshal.FreeHGlobal(name);
            Marshal.FreeHGlobal(description);
        }
    }

    public void SetBlocked(string macAddress, bool blocked) => SetBlocked(macAddress, blocked, blocked);

    /// <summary>Sets inbound and outbound directional block filters independently.</summary>
    public void SetBlocked(string macAddress, bool inboundBlocked, bool outboundBlocked)
    {
        if (!TryParseMac(macAddress, out var bytes)) throw new ArgumentException("Invalid client MAC address.", nameof(macAddress));
        lock (_gate)
        {
            if (!_started || _engine == IntPtr.Zero) throw new InvalidOperationException("WFP block engine is not running.");
            var key = macAddress.ToUpperInvariant();
            SetDirectionFilter(key, bytes, "INBOUND", InboundEthernetLayer, inboundBlocked);
            SetDirectionFilter(key, bytes, "OUTBOUND", OutboundEthernetLayer, outboundBlocked);
        }
    }

    /// <summary>Blocks IP destinations only for packets forwarded from the hotspot adapter. The rules are temporary WFP filters.</summary>
    public void SetBlockedWebsiteAddresses(IEnumerable<IPAddress> addresses)
    {
        var desired = addresses.Where(NetworkPolicy.Usable)
            .Select(address => address.ToString())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        lock (_gate)
        {
            if (!_started || _engine == IntPtr.Zero) throw new InvalidOperationException("WFP block engine is not running.");

            foreach (var existing in _websiteFilterIds.Keys.Where(key => !desired.Contains(key)).ToArray())
            {
                var result = Native.FwpmFilterDeleteById0(_engine, _websiteFilterIds[existing]);
                if (result != 0 && result != 0x80320003)
                    throw new Win32Exception(unchecked((int)result), $"Could not remove website destination filter for {existing}.");
                _websiteFilterIds.Remove(existing);
            }

            var errors = new List<string>();
            foreach (var ipText in desired)
            {
                if (_websiteFilterIds.ContainsKey(ipText)) continue;
                if (!IPAddress.TryParse(ipText, out var address)) continue;
                try { _websiteFilterIds[ipText] = AddForwardFilter(address.AddressFamily == AddressFamily.InterNetworkV6, address, ForwardRule.WebsiteBlock); }
                catch (Win32Exception ex) { errors.Add($"{ex.Message} (0x{ex.NativeErrorCode:X8})"); }
            }
            if (errors.Count != 0) throw new InvalidOperationException($"{errors.Count} filter(s) failed. {errors[0]}");
        }
    }

    // At IPFORWARD, restrict only originating traffic from the selected sharing
    // adapter. Explicit priorities prevent an approved source from bypassing a
    // website deny. Permit is soft, so other WFP sublayers can still block.
    private enum ForwardRule { DefaultDeny, ApprovedSource, WebsiteBlock }

    public void EnableDefaultDenyForwarding()
    {
        lock (_gate)
        {
            if (!_started || _engine == IntPtr.Zero) throw new InvalidOperationException("WFP block engine is not running.");
            if (_defaultDenyForwarding) return;
            InTransaction(() =>
            {
                AddForwardFilter(false, null, ForwardRule.DefaultDeny);
                AddForwardFilter(true, null, ForwardRule.DefaultDeny);
            });
            _defaultDenyForwarding = true;
        }
    }

    public void SetApprovedForwardingSources(IEnumerable<IPAddress> addresses)
    {
        var desired = addresses.Where(NetworkPolicy.Usable).ToHashSet();
        lock (_gate)
        {
            if (!_defaultDenyForwarding || !_started) throw new InvalidOperationException("Default-deny forwarding is not active.");
            if (desired.SetEquals(_approvedSourceFilterIds.Keys)) return;
            var next = new Dictionary<IPAddress, ulong>(_approvedSourceFilterIds);
            InTransaction(() =>
            {
                foreach (var address in next.Keys.Where(ip => !desired.Contains(ip)).ToArray())
                {
                    var result = Native.FwpmFilterDeleteById0(_engine, next[address]);
                    if (result != 0 && result != 0x80320003)
                        throw new Win32Exception(unchecked((int)result), $"Could not revoke forwarding approval for {address}.");
                    next.Remove(address);
                }
                foreach (var address in desired)
                {
                    if (next.ContainsKey(address)) continue;
                    next[address] = AddForwardFilter(address.AddressFamily == AddressFamily.InterNetworkV6, address, ForwardRule.ApprovedSource);
                }
            });
            _approvedSourceFilterIds = next;
        }
    }

    private void InTransaction(Action update)
    {
        var status = Native.FwpmTransactionBegin0(_engine, 0);
        if (status != 0) throw new Win32Exception(unchecked((int)status), "Could not begin WFP filter transaction.");
        try
        {
            update();
            status = Native.FwpmTransactionCommit0(_engine);
            if (status != 0) throw new Win32Exception(unchecked((int)status), "Could not commit WFP filter transaction.");
        }
        catch
        {
            _ = Native.FwpmTransactionAbort0(_engine);
            throw;
        }
    }

    private ulong AddForwardFilter(bool ipv6, IPAddress? address, ForwardRule rule)
    {
        var maskPointer = IntPtr.Zero;
        var conditionArray = IntPtr.Zero;
        var name = Marshal.StringToHGlobalUni($"Hotspot Manager {rule} {address}");
        var description = Marshal.StringToHGlobalUni("Interface-scoped forwarding and website policy.");
        try
        {
            var conditions = new List<FwpmFilterCondition0>
            {
                new()
                {
                    FieldKey = SourceInterfaceIndexCondition,
                    MatchType = 0,
                    ConditionValue = new FwpConditionValue { Type = 3, UInt32 = _interfaceIndex } // FWP_UINT32
                }
            };
            if (address != null)
            {
                var bytes = address.GetAddressBytes();
                maskPointer = Marshal.AllocHGlobal(ipv6 ? 16 : Marshal.SizeOf<FwpV4AddressAndMask>());
                if (ipv6) Marshal.Copy(bytes, 0, maskPointer, 16);
                else Marshal.StructureToPtr(new FwpV4AddressAndMask
                {
                    Address = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3],
                    Mask = uint.MaxValue
                }, maskPointer, false);
                conditions.Add(new FwpmFilterCondition0
                {
                    FieldKey = rule == ForwardRule.ApprovedSource ? SourceAddressCondition : DestinationAddressCondition,
                    MatchType = 0,
                    ConditionValue = new FwpConditionValue { Type = ipv6 ? 11u : 256u, Pointer = maskPointer }
                });
            }
            var size = Marshal.SizeOf<FwpmFilterCondition0>();
            conditionArray = Marshal.AllocHGlobal(size * conditions.Count);
            for (var i = 0; i < conditions.Count; i++)
                Marshal.StructureToPtr(conditions[i], IntPtr.Add(conditionArray, i * size), false);

            var permit = rule == ForwardRule.ApprovedSource;
            var filter = new FwpmFilter0
            {
                FilterKey = Guid.NewGuid(),
                DisplayData = new FwpmDisplayData0 { Name = name, Description = description },
                Flags = permit ? 0u : 0x00000008u, // CLEAR_ACTION_RIGHT only for deny
                LayerKey = ipv6 ? IpForwardV6Layer : IpForwardV4Layer,
                SubLayerKey = _sublayerKey,
                Weight = new FwpValue { Type = 1, UInt8 = rule switch
                {
                    ForwardRule.WebsiteBlock => 15,
                    ForwardRule.ApprovedSource => 8,
                    _ => 0
                } }, // FWP_UINT8 prioritizes the high four bits
                NumFilterConditions = (uint)conditions.Count,
                FilterCondition = conditionArray,
                Action = new FwpmAction0 { Type = permit ? 0x00001002u : 0x00001001u }
            };
            var result = Native.FwpmFilterAdd0(_engine, ref filter, IntPtr.Zero, out var filterId);
            if (result != 0) throw new Win32Exception(unchecked((int)result), $"WFP rejected {rule} filter for {address}.");
            return filterId;
        }
        finally
        {
            if (conditionArray != IntPtr.Zero) Marshal.FreeHGlobal(conditionArray);
            if (maskPointer != IntPtr.Zero) Marshal.FreeHGlobal(maskPointer);
            Marshal.FreeHGlobal(name);
            Marshal.FreeHGlobal(description);
        }
    }

    private void SetDirectionFilter(string macKey, byte[] macBytes, string direction, Guid layer, bool shouldBlock)
    {
        var filterKey = macKey + "|" + direction;
        var hasFilter = _filterIds.TryGetValue(filterKey, out var ids) && ids.Count > 0;
        if (shouldBlock && !hasFilter)
        {
            var id = AddMacFilter(layer, macBytes, macKey, direction.ToLowerInvariant());
            _filterIds[filterKey] = new List<ulong> { id };
            return;
        }
        if (!shouldBlock && hasFilter)
        {
            uint result = Native.FwpmFilterDeleteById0(_engine, ids![0]);
            if (result != 0 && result != 0x80320003) // FWP_E_FILTER_NOT_FOUND
                throw new Win32Exception(unchecked((int)result), $"Could not remove the {direction.ToLowerInvariant()} block filter for {macKey}.");
            _filterIds.Remove(filterKey);
        }
    }

    private ulong AddMacFilter(Guid layer, byte[] mac, string textMac, string direction)
    {
        var macPointer = Marshal.AllocHGlobal(6);
        var conditionArray = IntPtr.Zero;
        var name = Marshal.StringToHGlobalUni($"Hotspot Manager block {textMac} {direction}");
        var description = Marshal.StringToHGlobalUni("Block frames to/from the selected hotspot client MAC on the hotspot virtual adapter.");
        try
        {
            Marshal.Copy(mac, 0, macPointer, 6);
            var conditions = new[]
            {
                new FwpmFilterCondition0
                {
                    FieldKey = MacRemoteAddressCondition,
                    MatchType = 0, // FWP_MATCH_EQUAL
                    ConditionValue = new FwpConditionValue { Type = 18, Pointer = macPointer } // FWP_BYTE_ARRAY6_TYPE
                },
                new FwpmFilterCondition0
                {
                    FieldKey = InterfaceIndexCondition,
                    MatchType = 0,
                    ConditionValue = new FwpConditionValue { Type = 3, UInt32 = _interfaceIndex } // FWP_UINT32
                }
            };
            var size = Marshal.SizeOf<FwpmFilterCondition0>();
            conditionArray = Marshal.AllocHGlobal(size * conditions.Length);
            for (var i = 0; i < conditions.Length; i++)
                Marshal.StructureToPtr(conditions[i], IntPtr.Add(conditionArray, i * size), false);

            var filter = new FwpmFilter0
            {
                FilterKey = Guid.NewGuid(),
                DisplayData = new FwpmDisplayData0 { Name = name, Description = description },
                Flags = 0x00000008, // FWPM_FILTER_FLAG_CLEAR_ACTION_RIGHT
                LayerKey = layer,
                SubLayerKey = _sublayerKey,
                Weight = new FwpValue { Type = 0 }, // FWP_EMPTY: system-assigned weight
                NumFilterConditions = (uint)conditions.Length,
                FilterCondition = conditionArray,
                Action = new FwpmAction0 { Type = 0x00001001 } // FWP_ACTION_BLOCK | FWP_ACTION_FLAG_TERMINATING
            };
            var result = Native.FwpmFilterAdd0(_engine, ref filter, IntPtr.Zero, out var filterId);
            if (result != 0) throw new Win32Exception(unchecked((int)result), $"WFP rejected the {direction} block filter for {textMac}.");
            return filterId;
        }
        finally
        {
            if (conditionArray != IntPtr.Zero) Marshal.FreeHGlobal(conditionArray);
            Marshal.FreeHGlobal(macPointer);
            Marshal.FreeHGlobal(name);
            Marshal.FreeHGlobal(description);
        }
    }

    private static bool TryParseMac(string value, out byte[] bytes)
    {
        bytes = Array.Empty<byte>();
        var parts = value.Split(':', '-', '.');
        if (parts.Length == 6 && parts.All(p => p.Length == 2 && byte.TryParse(p, System.Globalization.NumberStyles.HexNumber, null, out _)))
        {
            bytes = parts.Select(p => byte.Parse(p, System.Globalization.NumberStyles.HexNumber)).ToArray();
            return true;
        }
        var digits = new string(value.Where(Uri.IsHexDigit).ToArray());
        if (digits.Length != 12) return false;
        bytes = Enumerable.Range(0, 6).Select(i => byte.Parse(digits.Substring(i * 2, 2), System.Globalization.NumberStyles.HexNumber)).ToArray();
        return true;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_engine != IntPtr.Zero)
            {
                // Dynamic WFP session deletion is fail-safe cleanup: closing the session removes all filters.
                try { Native.FwpmEngineClose0(_engine); } catch { }
            }
            _engine = IntPtr.Zero;
            _filterIds.Clear();
            _websiteFilterIds.Clear();
            _approvedSourceFilterIds.Clear();
            _defaultDenyForwarding = false;
            _started = false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FwpmDisplayData0 { public IntPtr Name; public IntPtr Description; }
    [StructLayout(LayoutKind.Sequential)]
    private struct FwpByteBlob { public uint Size; public IntPtr Data; }
    [StructLayout(LayoutKind.Sequential)]
    private struct FwpmSession0
    {
        public Guid SessionKey;
        public FwpmDisplayData0 DisplayData;
        public uint Flags;
        public uint TxnWaitTimeoutInMSec;
        public uint ProcessId;
        public IntPtr Sid;
        public IntPtr Username;
        public int KernelMode;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct FwpmSubLayer0
    {
        public Guid SubLayerKey;
        public FwpmDisplayData0 DisplayData;
        public uint Flags;
        public IntPtr ProviderKey;
        public FwpByteBlob ProviderData;
        public ushort Weight;
    }
    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct FwpValue
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public byte UInt8;
        [FieldOffset(8)] public ushort UInt16;
        [FieldOffset(8)] public uint UInt32;
        [FieldOffset(8)] public IntPtr Pointer;
    }
    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct FwpConditionValue
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public uint UInt32;
        [FieldOffset(8)] public IntPtr Pointer;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct FwpV4AddressAndMask
    {
        public uint Address;
        public uint Mask;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct FwpmFilterCondition0
    {
        public Guid FieldKey;
        public uint MatchType;
        public FwpConditionValue ConditionValue;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct FwpmAction0 { public uint Type; public Guid CalloutKey; }
    [StructLayout(LayoutKind.Sequential)]
    private struct FwpmFilter0
    {
        public Guid FilterKey;
        public FwpmDisplayData0 DisplayData;
        public uint Flags;
        public IntPtr ProviderKey;
        public FwpByteBlob ProviderData;
        public Guid LayerKey;
        public Guid SubLayerKey;
        public FwpValue Weight;
        public uint NumFilterConditions;
        public IntPtr FilterCondition;
        public FwpmAction0 Action;
        public ulong RawContext;
        public ulong ContextUnionPadding; // native union also holds a 16-byte GUID
        public IntPtr Reserved;
        public ulong FilterId;
        public FwpValue EffectiveWeight;
    }

    private static class Native
    {
        [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern uint FwpmEngineOpen0(string? serverName, uint authnService, IntPtr authIdentity, ref FwpmSession0 session, out IntPtr engineHandle);
        [DllImport("fwpuclnt.dll", SetLastError = true)]
        internal static extern uint FwpmSubLayerAdd0(IntPtr engineHandle, ref FwpmSubLayer0 subLayer, IntPtr securityDescriptor);
        [DllImport("fwpuclnt.dll", SetLastError = true)]
        internal static extern uint FwpmFilterAdd0(IntPtr engineHandle, ref FwpmFilter0 filter, IntPtr securityDescriptor, out ulong id);
        [DllImport("fwpuclnt.dll", SetLastError = true)]
        internal static extern uint FwpmFilterDeleteById0(IntPtr engineHandle, ulong id);
        [DllImport("fwpuclnt.dll", SetLastError = true)]
        internal static extern uint FwpmTransactionBegin0(IntPtr engineHandle, uint flags);
        [DllImport("fwpuclnt.dll", SetLastError = true)]
        internal static extern uint FwpmTransactionCommit0(IntPtr engineHandle);
        [DllImport("fwpuclnt.dll", SetLastError = true)]
        internal static extern uint FwpmTransactionAbort0(IntPtr engineHandle);
        [DllImport("fwpuclnt.dll", SetLastError = true)]
        internal static extern uint FwpmEngineClose0(IntPtr engineHandle);
    }
}

public sealed class SiteVisitDetectedEventArgs(string macAddress, string ipAddress, string domain, DateTime timestampUtc) : EventArgs
{
    public string MacAddress { get; } = macAddress;
    public string IpAddress { get; } = ipAddress;
    public string Domain { get; } = domain;
    public DateTime TimestampUtc { get; } = timestampUtc;
}
