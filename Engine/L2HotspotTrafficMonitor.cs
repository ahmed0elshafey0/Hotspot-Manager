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
    private readonly object _lifecycle = new();
    private readonly object _captureCallbacks = new();
    private int _generation;
    private bool _disposed;
    private ICaptureDevice? _device;
    private WfpMacBlockManager? _blocker;
    private int _interfaceIndex;
    private string _adapterName = "";
    private volatile string? _failureMessage;
    private string? _enforcementError;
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
    internal readonly SitePolicy Sites = new();
    private readonly object _siteGate = new();
    private bool _siteInstalled;
    private long _retrySites;
    private volatile string? _siteError;

    private void ApplySites(long now)
    {
        if (!Monitor.TryEnter(_siteGate)) return;
        try
        {
            if (now < _retrySites || _stopRequested || _blocker == null) return;
            if (!Sites.Enabled && !_siteInstalled) { _siteError = null; return; }
            var flows = Sites.Snapshot(now);
            _blocker.SetSiteFlows(flows);
            _siteInstalled = flows.Count != 0;
            _siteError = null;
        }
        catch (Exception ex) { _siteError = "Site policy: " + ex.Message; _retrySites = now + 1000; }
        finally { Monitor.Exit(_siteGate); }
    }

    private Timer? _bandwidthTimer;
    private readonly VisitWindow _visits = new();
    private readonly MonitorTick _tick = new();
    private readonly object _websiteAddressesGate = new();
    private readonly TikTokHello _hello = new();
    private NativeClassifier? _classifier;
    private LocalDnsFilter? _localDns;
    private string? _dnsError;
    private long _helloMatches, _udp443Seen, _dnsMatches;
    private volatile bool _inspectPorts;
    private volatile string[] _visitRules = [];
    private volatile string[] _appProfiles = [];
    private bool FamilyActive => _appProfiles.Contains(FamilyDomains.Profile);
    private long _familyHits;
    private string? FamilyStatus => !FamilyActive ? null : FamilyDomains.Current.Count == 0
        ? "Local family list unavailable"
        : $"Adult domains {FamilyDomains.Current.Count} · Filter requests {Interlocked.Read(ref _familyHits)}";

    private bool InterestedInDns(string host) =>
        (Sites.Enabled && Sites.Interested(host)) || LocalDnsFilter.Deny(host, _visitRules);

    private string? ActiveProfile(string host)
    {
        foreach (var profile in _appProfiles)
            if (profile == FamilyDomains.Profile ? FamilyDomains.Current.Matches(host) :
                NetworkPolicy.MatchesSite(profile, host)) return profile;
        return null;
    }
    private volatile string? _appError;
    private long _nextAppCleanup;
    public string AppStatus => !IsRunning ? "" : _appError ?? (_appProfiles.Length == 0 ? "" :
        $"Temporary app filters: {_blocker?.AppBlockCount ?? 0} (client/server pairs, up to 2 minutes)");
    public string AdvancedStatus => !IsRunning ? "" : string.Join("   •   ", new[] {
        FamilyStatus, _dnsError ?? _localDns?.Status, _classifier?.Status,
        _inspectPorts ? $"Session observations: UDP 443 {Interlocked.Read(ref _udp443Seen)} · SNI {Interlocked.Read(ref _helloMatches)} · DNS replies {Interlocked.Read(ref _dnsMatches)}" : null
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    private bool AllowedDnsClient(IPAddress address) =>
        Volatile.Read(ref _activeByMac).Any(p => p.Value.ClientIps.Contains(address) && !ShouldBlock(p.Value));

    public void ConfigureFilters(EngineSettings settings, string[] rules, string? sourceId)
    {
        lock (_lifecycle)
        {
            if (IsRunning && !_stopRequested) ConfigureActiveFilters(settings, rules, sourceId);
        }
    }

    private void ConfigureActiveFilters(EngineSettings settings, string[] rules, string? sourceId)
    {
        bool enabled = settings.WebsiteFiltersEnabled;
        _visitRules = enabled ? rules : [];
        var profiles = enabled ? rules.Select(d => NetworkPolicy.Profile(d) is { Length: > 0 } app ? app : d).Distinct().ToArray() : [];
        if (enabled && settings.BlockAdultSites) profiles = [.. profiles, FamilyDomains.Profile];
        _inspectPorts = enabled && (Sites.Enabled || profiles.Length > 0 || settings.ReduceQuicDiscovery || settings.LimitEncryptedDns);
        lock (_websiteAddressesGate)
        {
            if (!_appProfiles.SequenceEqual(profiles))
            {
                _appProfiles = profiles;
                _hello.Clear();
                CleanupApp();
            }
            if ((Sites.Enabled || profiles.Length > 0) && settings.UseNdpi)
                _classifier ??= new NativeClassifier(ApplyNativeMatch) { FamilyEnabled = () => FamilyActive, ScopedHost = host => Sites.Interested(host) || ActiveProfile(host) != null };
            else
            {
                _classifier?.Dispose();
                _classifier = null;
            }
        }
        _dnsError = null;
        if (!settings.LocalDnsEnabled)
        {
            RetireLocalDns()?.Dispose();
            return;
        }
        try
        {
            var nics = NetworkInterface.GetAllNetworkInterfaces();
            var address = nics.First(n => n.Id.Equals(CaptureAdapterId, StringComparison.OrdinalIgnoreCase))
                .GetIPProperties().UnicastAddresses.Select(a => a.Address)
                .OrderByDescending(ip => ip.Equals(_ethernetGateway))
                .First(ip => ip.AddressFamily == AddressFamily.InterNetwork && NetworkPolicy.Usable(ip));
            bool family = enabled && settings.BlockAdultSites;
            var upstream = nics.FirstOrDefault(n => n.Id.Equals(sourceId, StringComparison.OrdinalIgnoreCase))
                ?.GetIPProperties().DnsAddresses.FirstOrDefault(ip => ip.AddressFamily == AddressFamily.InterNetwork &&
                    !ip.Equals(address) && !IPAddress.IsLoopback(ip));
            if (family && upstream == null) upstream = LocalDnsFilter.FamilyPrimary.Address;
            if (upstream == null) throw new InvalidOperationException("Choose a source adapter with an IPv4 DNS server.");
            if (_localDns?.Address.Equals(address) == true && _localDns.Upstream.Equals(upstream))
                _localDns.SetRules(rules, enabled && settings.ReduceQuicDiscovery, enabled && settings.LimitEncryptedDns, family: family);
            else
            {
                RetireLocalDns()?.Dispose();
                _localDns = new LocalDnsFilter(address, new IPEndPoint(upstream, 53), AllowedDnsClient, rules,
                    reduceQuic: enabled && settings.ReduceQuicDiscovery, limitEncrypted: enabled && settings.LimitEncryptedDns, family: family);
                _localDns.ClientDenied = Sites.DenyAddress;
                _localDns.Refused += OnDnsRefused;
            }
        }
        catch (Exception ex)
        {
            RetireLocalDns()?.Dispose();
            _dnsError = "Local DNS unavailable. " + ex.Message;
        }
    }

    private LocalDnsFilter? RetireLocalDns()
    {
        var dns = Interlocked.Exchange(ref _localDns, null);
        if (dns != null) dns.Refused -= OnDnsRefused;
        return dns;
    }

    private void OnDnsRefused(IPAddress ip, string host, string method)
    {
        foreach (var entry in Volatile.Read(ref _activeByMac))
        {
            if (!entry.Value.ClientIps.Contains(ip)) continue;
            RecordAttempt(entry.Key, ip.ToString(), host, method, "Blocked");
            return;
        }
    }

    private void RecordAttempt(string mac, string ip, string host, string method, string outcome)
    {
        if (_stopRequested || !ShouldReportDomain(mac, outcome + "|" + host)) return;
        SiteVisitDetected?.Invoke(this, new SiteVisitDetectedEventArgs(mac, ip, host, DateTime.UtcNow, method, outcome));
    }

    // Record evidence before WFP can reject a destination or throw. The database
    // merges any stronger outcome for this client and domain into the same visit.
    internal bool ApplyMatchedFilter(string mac, IPAddress client, IPAddress server, string profile, string? host, string method)
    {
        var source = method + (profile == FamilyDomains.Profile ? " · Family" : " · Website rule");
        if (host != null) RecordAttempt(mac, client.ToString(), host, source, "Rule match");
        if (_blocker?.BlockApp(mac, client, server, profile, Environment.TickCount64) != true) return false;
        if (host != null) RecordAttempt(mac, client.ToString(), host, source, "Filter applied");
        if (profile == FamilyDomains.Profile) Interlocked.Increment(ref _familyHits);
        return true;
    }

    private void ApplyNativeMatch(NativeClassifier classifier, string mac, IPAddress client, IPAddress server, string profile, string? host, bool quic)
    {
        lock (_websiteAddressesGate)
        {
            if (_stopRequested || _classifier != classifier ||
                !Volatile.Read(ref _activeByMac).TryGetValue(mac, out var runtime) ||
                !runtime.ClientIps.Contains(client) || ShouldBlock(runtime)) return;
            var matchedHost = host ?? profile;
            if (Sites.Enabled && Sites.Learn(mac,matchedHost,[server],Environment.TickCount64))
                RecordAttempt(mac,client.ToString(),matchedHost,quic ? "QUIC / nDPI · Website rule" : "TLS / nDPI · Website rule","Rule match");
            if (!_appProfiles.Contains(profile))
            {
                if (host == null || ActiveProfile(host) is not { } match) return;
                profile = match;
            }
            try
            {
                ApplyMatchedFilter(mac, client, server, profile, host, quic ? "QUIC / nDPI" : "TLS / nDPI");
            }
            catch (Exception ex) { _appError = "nDPI filter failed. " + ex.Message; }
        }
    }

    private IPAddress[] _blockedWebsiteAddresses = Array.Empty<IPAddress>();

    public event EventHandler<DeviceQuotaExceededEventArgs>? DeviceQuotaReached;
    public event EventHandler<SiteVisitDetectedEventArgs>? SiteVisitDetected;
    private readonly AppDnsTracker _appDns = new();
    internal event Action<string, IPAddress[]>? AppResolved;
    public event EventHandler? TotalQuotaReached;

    public string? CaptureAdapterId { get; private set; }
    public bool IsRunning => Volatile.Read(ref _running) == 1;
    public string Status => !IsRunning
        ? $"L2 meter: OFF{(string.IsNullOrWhiteSpace(_failureMessage) ? "" : " — " + _failureMessage)}"
        : string.IsNullOrWhiteSpace(_enforcementError)
            ? $"L2 meter: RUNNING • {_adapterName} • WFP engine open (verify blocking)"
            : $"L2 meter: RUNNING • BLOCKING ERROR: {_enforcementError}";
    public string? FailureMessage => _failureMessage;
    public bool WfpLoaded => _blocker != null;
    public string? ClassifierState => _classifier?.Status;
    public string? DnsState => _dnsError ?? _localDns?.Status;
    public string? EnforcementError => _siteError ?? _enforcementError;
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
            .Where(AppDnsTracker.PublicDestination)
            .Distinct()
            .ToArray();
        lock (_websiteAddressesGate)
        {
            _blockedWebsiteAddresses = normalized;

            if (IsRunning && _blocker != null) _blocker.SetBlockedWebsiteAddresses(normalized);
        }
    }

    private bool _wifi=true;
    internal bool IsWifi => _wifi;
    private TrafficScope _scope=new();
    private long _lanBytes,_lastLanBytes;
    internal long LanBytes=>Interlocked.Read(ref _lanBytes);
    internal double LanMbps { get; private set; }
    public Task StartWifiAsync()
    {
        lock (_lifecycle)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (IsRunning) return Task.CompletedTask;
            return StartWifiCoreAsync();
        }
    }

    private async Task StartWifiCoreAsync()
    {
        EnsureUnbound();
        _wifi = true;
        // Protect the virtual adapter before waiting for DHCP or the Npcap binding.
        var candidates = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up)
            .Select(n => (Adapter: n, Score: WifiCaptureScore(n.NetworkInterfaceType, n.Name, n.Description,
                n.GetIPProperties().UnicastAddresses.Select(a => a.Address))))
            .Where(c => c.Score > 0).OrderByDescending(c => c.Score).ToList();
        if (candidates.Count == 0 || candidates.Count > 1 && candidates[0].Score == candidates[1].Score)
            throw new InvalidOperationException("Cannot identify a unique Wi-Fi Direct hotspot. Disconnect wireless displays and restart Windows Mobile Hotspot.");
        var adapter = candidates[0].Adapter;
        ProtectAdapter(adapter);
        await OpenWithRetryAsync(() =>
        {
            var (current, device) = ResolveCaptureDevice(adapter.Id);
            if (current.GetIPProperties().GetIPv4Properties()?.Index != _interfaceIndex)
                throw new InvalidOperationException("Wi-Fi Direct changed during startup. Restart the hotspot.");
            StartCapture(device);
        }, Task.Delay);
    }

    // Install default-deny before ICS can forward packets. Keep the same WFP
    // session while Windows rebinds Npcap, including during rollback.
    private IPAddress? _ethernetGateway;
    public void PrepareEthernet(string id, IPAddress? gateway = null)
    {
        lock (_lifecycle)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            PrepareEthernetCore(id, gateway);
        }
    }

    private void PrepareEthernetCore(string id, IPAddress? gateway)
    {
        EnsureUnbound();
        _wifi=false;
        SetTotalQuota(0,false);
        _ethernetGateway = gateway;
        if (!Guid.TryParse(id, out var requested)) throw new ArgumentException("Invalid Ethernet adapter ID.");
        var adapter = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
            Guid.TryParse(n.Id, out var actual) && actual == requested)
            ?? throw new InvalidOperationException("Ethernet adapter unavailable. Refresh adapters and retry.");
        if (adapter.OperationalStatus != OperationalStatus.Up)
            throw new InvalidOperationException($"Connect the cable and enable '{adapter.Name}' before starting sharing.");
        ProtectAdapter(adapter);
    }

    private void EnsureUnbound()
    {
        if (_blocker != null || _device != null)
            throw new InvalidOperationException("Stop the current monitor before preparing another adapter.");
    }

    private void ProtectAdapter(NetworkInterface adapter)
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
            throw new PlatformNotSupportedException("The L2 monitor requires Windows x64.");
        CaptureAdapterId = adapter.Id;
        _interfaceIndex = adapter.GetIPProperties().GetIPv4Properties()?.Index
            ?? throw new InvalidOperationException($"Enable IPv4 on '{adapter.Name}' before starting sharing.");
        _adapterName = $"{adapter.Name} (ifIndex {_interfaceIndex})";
        var blocker = new WfpMacBlockManager(_interfaceIndex);
        try { blocker.Start(); }
        catch { blocker.Dispose(); throw; }
        _blocker = blocker;
    }

    public Task StartEthernetAsync()
    {
        lock (_lifecycle)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (IsRunning) return Task.CompletedTask;
            if (_wifi || _blocker == null || CaptureAdapterId == null)
                throw new InvalidOperationException("Prepare the Ethernet adapter first.");
            return StartEthernetCoreAsync(CaptureAdapterId);
        }
    }

    private async Task StartEthernetCoreAsync(string id)
    {
        try
        {
            await OpenWithRetryAsync(() =>
            {
                var (adapter, device) = ResolveCaptureDevice(id);
                if (adapter.GetIPProperties().GetIPv4Properties()?.Index != _interfaceIndex)
                    throw new InvalidOperationException("Ethernet interface index changed. Refresh adapters and retry.");
                StartCapture(device);
            }, Task.Delay);
        }
        catch (Exception ex) when (IsAdapterUnavailable(ex))
        {
            throw new InvalidOperationException($"Npcap could not open {_adapterName}. Check the cable and the Npcap Packet Driver binding in this Ethernet adapter's properties (ncpa.cpl). If missing, repair Npcap and restart Windows.\n\n{ex.Message}", ex);
        }
    }

    // Never hold the lifecycle lock across a retry delay. A stopped monitor must
    // not reopen the adapter, even if the same instance has already restarted.
    internal Task OpenWithRetryAsync(Action open, Func<int, Task> delay)
    {
        int generation;
        lock (_lifecycle)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            generation = ++_generation;
        }
        return RetryAdapterAsync(() =>
        {
            lock (_lifecycle)
            {
                if (_generation != generation)
                    throw new OperationCanceledException("Capture startup was superseded.");
                if (_device != null) throw new InvalidOperationException("Capture is already attached.");
                open();
            }
        }, delay);
    }

    internal sealed class AdapterPendingException(string message) : Exception(message);

    private static bool IsAdapterUnavailable(Exception ex) =>
        ex is AdapterPendingException or NetworkInformationException ||
        ex is PcapException && (ex.Message.Contains("2150891563") ||
            ex.Message.Contains("8034002b", StringComparison.OrdinalIgnoreCase) ||
            ex.Message.Contains("interface was not found", StringComparison.OrdinalIgnoreCase));

    internal static async Task RetryAdapterAsync(Action open, Func<int, Task> delay)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { open(); return; }
            catch (Exception ex) when (attempt < 10 && IsAdapterUnavailable(ex))
            {
                await delay(1000);
            }
        }
    }

    private void StartCapture(ICaptureDevice pcapDevice)
    {
        AttachCapture(pcapDevice, ConfigureCapture);
    }

    private void ConfigureCapture()
    {
        // Website policy failures must not tear down capture or the rate limiter.
        lock (_websiteAddressesGate)
            if (_blockedWebsiteAddresses.Length > 0) _blocker!.SetBlockedWebsiteAddresses(_blockedWebsiteAddresses);
        var nics = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up);
        _scope=new TrafficScope(nics.SelectMany(n=>n.GetIPProperties().UnicastAddresses
            .Select(a=>(a.Address,n.Id.Equals(CaptureAdapterId,StringComparison.OrdinalIgnoreCase)
                ? a.PrefixLength : a.Address.GetAddressBytes().Length*8))));
        _blocker!.SetLocalPrefixes(_scope);
        _appDns.SetResolvers(nics.SelectMany(n => n.GetIPProperties().DnsAddresses)
            .Concat(nics.Where(n => n.Id.Equals(CaptureAdapterId, StringComparison.OrdinalIgnoreCase))
                .SelectMany(n => n.GetIPProperties().UnicastAddresses.Select(a => a.Address))));
    }

    // The caller owns the lifecycle lock from adapter resolution through startup.
    internal void AttachCapture(ICaptureDevice pcapDevice, Action configure)
    {
        if (!Monitor.IsEntered(_lifecycle)) throw new InvalidOperationException("Missing capture ownership.");
        _device = pcapDevice;
        try
        {
            configure();
            _device.OnPacketArrival += Device_OnPacketArrival;
            _device.OnCaptureStopped += CaptureStopped;
            _device.Open();
            _stopRequested = false;
            _failureMessage = null;
            _device.StartCapture();
            Volatile.Write(ref _running, 1);
            if (_failureMessage is { } failure) throw new InvalidOperationException(failure);
            _bandwidthTimer = new Timer(BandwidthTimerTick, null, 25, 25);
            _enforcementError = null;
            ApplyAllPolicies();
        }
        catch
        {
            // Keep the WFP session during an adapter retry.
            CloseCapture();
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
            runtime.ClientIps = (client.IpAddresses ?? Array.Empty<string>())
                .Select(value => IPAddress.TryParse(value, out var ip) ? ip : null)
                .OfType<IPAddress>().ToArray();
            runtime.LastKnownIp = client.IpAddresses?.FirstOrDefault(ip => IPAddress.TryParse(ip, out _)) ?? runtime.LastKnownIp;
            active[mac] = runtime;
        }
        Volatile.Write(ref _activeByMac, active);
        Sites.Clients(active.SelectMany(p => p.Value.ClientIps.Select(ip => (p.Key,ip))));
        ApplyAllPolicies();
    }

    // Reuse group budgets between dispatcher samples.
    private readonly object _groupSync = new();
    private HashSet<string> _groupMembers = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<Guid,GroupRate> _rates=new();
    private volatile GroupRate[] _activeRates=[];
    internal void SyncSharedAllowances(IEnumerable<DeviceGroup> groups,IReadOnlyList<BandwidthProfile> profiles)
    {
        lock (_groupSync)
        {
            var next = new Dictionary<string,GroupRate>(StringComparer.OrdinalIgnoreCase);
            var rates=new Dictionary<Guid,GroupRate>();
            foreach (var group in groups)
            {
                if (!group.ShareSpeed) continue;
                var profile=profiles.FirstOrDefault(p=>p.Id==group.ProfileId);
                var pool=_rates.GetValueOrDefault(group.Id)??new GroupRate();
                var (down, up) = group.Limits(profile);
                pool.Configure(RateToBytesPerSecond(down), RateToBytesPerSecond(up), Environment.TickCount64);
                rates[group.Id]=pool;
                foreach (var mac in group.Members)
                    if (TryNormalizeMac(mac,out var normalized)) next[normalized]=pool;
            }
            _rates=rates;
            _activeRates=rates.Values.ToArray();
            if (_groupMembers.Count==0 && next.Count==0) return;
            var affected=_groupMembers.Union(next.Keys,StringComparer.OrdinalIgnoreCase)
                .Select(mac=>_runtimeByMac.GetOrAdd(mac,k=>new ClientRuntime(k))).ToArray();
            foreach(var runtime in affected) runtime.Rate=next.GetValueOrDefault(runtime.MacAddress);
            _groupMembers=next.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var runtime in affected) ApplyPolicy(runtime);
        }
    }

    public void SetDevicePolicy(string macAddress, bool internetEnabled, long quotaBytes, bool quotaEnabled, double downloadLimitMbps = 0, double uploadLimitMbps = 0, long quotaPeriodUsedBytes = -1)
    {
        if (!TryNormalizeMac(macAddress, out var mac)) return;
        var runtime = _runtimeByMac.GetOrAdd(mac, key => new ClientRuntime(key));
        lock (runtime.SampleGate)
        {
            Volatile.Write(ref runtime.InternetEnabled, internetEnabled ? 1 : 0);
            Interlocked.Exchange(ref runtime.QuotaBytes, Math.Max(0, quotaBytes));
            Volatile.Write(ref runtime.QuotaEnabled, quotaEnabled && quotaBytes > 0 ? 1 : 0);
            // UI counters include the last drain. Retain packets captured since then
            // when switching cycles or applying a new limit to the same device.
            if (quotaPeriodUsedBytes >= 0)
            {
                var pending = runtime.Pending.Total;
                Interlocked.Exchange(ref runtime.QuotaPeriodUsedBytes,
                    Math.Min(long.MaxValue - pending, quotaPeriodUsedBytes) + pending);
            }
        }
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
        Volatile.Write(ref _totalQuotaEnabled, _wifi && enabled && quotaBytes > 0 ? 1 : 0);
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
        // Outstanding samples also belong to the calendar and lifetime totals.
        if (resetQuotaUsage)
        {
            lock (runtime.SampleGate)
                Interlocked.Exchange(ref runtime.QuotaPeriodUsedBytes, runtime.Pending.Total);
        }
        Interlocked.Exchange(ref runtime.QuotaNotified, 0);
        ApplyPolicy(runtime);
    }

    /// <summary>Reset only the quota-cycle counter after a daily/weekly/monthly rollover.</summary>
    public void ResetDeviceQuotaUsage(string macAddress, long restored = 0)
    {
        if (!TryNormalizeMac(macAddress, out var mac) || !_runtimeByMac.TryGetValue(mac, out var runtime)) return;
        lock (runtime.SampleGate)
            Interlocked.Exchange(ref runtime.QuotaPeriodUsedBytes,
                Math.Min(long.MaxValue - runtime.Pending.Total, restored) + runtime.Pending.Total);
        Interlocked.Exchange(ref runtime.QuotaNotified, 0);
        ApplyPolicy(runtime);
    }

    public void ResetSession()
    {
        Interlocked.Exchange(ref _lanBytes,0);
        _lastLanBytes=0;
        LanMbps=0;
        Interlocked.Exchange(ref _sessionTotalBytes, 0);
        Interlocked.Exchange(ref _downloadBytes, 0);
        Interlocked.Exchange(ref _uploadBytes, 0);
        Interlocked.Exchange(ref _totalQuotaEventRaised, 0);
        foreach (var runtime in _runtimeByMac.Values)
        {
            Interlocked.Exchange(ref runtime.SessionReceivedBytes, 0);
            Interlocked.Exchange(ref runtime.SessionSentBytes, 0);
            Interlocked.Exchange(ref runtime.SessionUsedBytes, 0);
            lock (runtime.SampleGate) runtime.Pending.Clear();
            Interlocked.Exchange(ref runtime.QuotaNotified, 0);
        }
        ApplyAllPolicies();
    }

    public IReadOnlyList<TrafficSample> DrainSamples(double intervalSeconds)
    {
        intervalSeconds = double.IsFinite(intervalSeconds) ? Math.Max(intervalSeconds, 0.1) : 2.0;
        var lan=LanBytes;
        LanMbps=(lan-_lastLanBytes)*8d/intervalSeconds/1_000_000;
        _lastLanBytes=lan;
        var samples = new List<TrafficSample>();
        foreach (var runtime in _runtimeByMac.Values)
        {
            lock (runtime.SampleGate)
                runtime.Pending.Drain(samples, runtime.MacAddress, runtime.LastKnownIp, intervalSeconds);
        }
        return samples;
    }

    private void CleanupApp()
    {
        lock (_websiteAddressesGate)
        {
            try
            {
                var active = Volatile.Read(ref _activeByMac);
                _blocker?.PruneApp(Environment.TickCount64, (mac, ip, profile) =>
                    _appProfiles.Contains(profile) && active.TryGetValue(mac, out var client) && client.ClientIps.Contains(ip));
                if (_appProfiles.Length == 0) _appError = null;
            }
            catch (Exception ex) { _appError = "Could not remove app filters. " + ex.Message; }
        }
    }

    internal static bool IsUdp443(ReadOnlySpan<byte> ip)
    {
        if (ip.Length < 28) return false;
        bool v6 = ip[0] >> 4 == 6;
        int offset = v6 ? 40 : (ip[0] & 15) * 4;
        if (v6 ? ip[6] != 17 : (ip[0] >> 4 != 4 || ip[9] != 17 || offset < 20 ||
            (ip[6] & 63) != 0 || ip[7] != 0)) return false;
        return ip.Length >= offset + 8 && ip[offset + 2] == 1 && ip[offset + 3] == 187;
    }

    private void Device_OnPacketArrival(object sender, PacketCapture capture)
    {
        lock (_captureCallbacks)
        {
            if (_stopRequested || !ReferenceEquals(sender, _device)) return;
            ProcessPacket(capture);
        }
    }

    private void ProcessPacket(PacketCapture capture)
    {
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
            if (etherType == 0x0800)
            {
                var name = ReadDhcp(data, offset + 2, out var message);
                if (name != null && _clientNames.Count < 4096) _clientNames[sourceMac] = name;
                if (message != null) _lastDhcp = message;
            }
            var destinationMac = FormatMac(data, 0);
            var active = Volatile.Read(ref _activeByMac);
            var sourceIsClient = active.TryGetValue(sourceMac, out var sourceRuntime);
            var destinationIsClient = active.TryGetValue(destinationMac, out var destinationRuntime);

            var runtime = sourceIsClient ? sourceRuntime : destinationIsClient ? destinationRuntime : null;
            if (runtime == null) return;
            Interlocked.Increment(ref _clientPacketsSeen);
            var lan=sourceIsClient && destinationIsClient || _scope.IsLan(data.AsSpan(offset+2),sourceIsClient);
            if(lan) Interlocked.Add(ref _lanBytes,data.Length);
            if(sourceIsClient && destinationIsClient) return;

            if (ShouldBlock(runtime))
            {
                // A successful block is already installed in WFP; do not call the WFP API
                // for every subsequent packet. Retry failures on the regular policy sync.
                if (!runtime.IsBlocked && Volatile.Read(ref runtime.PolicyAttemptFailed) == 0)
                    ApplyPolicy(runtime);
                return;
            }

            if (sourceIsClient && _inspectPorts && IsUdp443(data.AsSpan(offset + 2)))
            {
                Interlocked.Increment(ref _udp443Seen);
                _classifier?.ObserveUdp(data.AsSpan(offset + 2), sourceMac, runtime.ClientIps);
            }

            if (sourceIsClient && (Sites.Enabled || _appProfiles.Length > 0 || _visitRules.Length > 0) &&
                _hello.Observe(data.AsSpan(offset + 2), sourceMac, Environment.TickCount64) is { } pair &&
                runtime.ClientIps.Contains(pair.Client))
            {
                if (Sites.Enabled && Sites.Learn(sourceMac,pair.Host,[pair.Server],Environment.TickCount64))
                    RecordAttempt(sourceMac,pair.Client.ToString(),pair.Host,"TLS / SNI · Website rule","Rule match");
                _classifier?.Submit(pair.Host, sourceMac, pair.Client, pair.Server);
                if (ActiveProfile(pair.Host) is { } profile)
                {
                    Interlocked.Increment(ref _helloMatches);
                    lock (_websiteAddressesGate)
                    {
                        if (_appProfiles.Contains(profile) && !_stopRequested)
                        {
                            try
                            {
                                if (ApplyMatchedFilter(sourceMac, pair.Client, pair.Server, profile, pair.Host, "TLS / SNI"))
                                    _appError = null;
                            }
                            catch (Exception ex) { _appError = "Could not apply app filter. " + ex.Message; }
                        }
                    }
                }
                else if (LocalDnsFilter.Deny(pair.Host, _visitRules))
                    RecordAttempt(sourceMac, pair.Client.ToString(), pair.Host, "TLS / SNI · Website rule", "Rule match");
            }

            if (_appDns.Observe(data, offset + 2, sourceIsClient ? sourceMac : destinationMac, sourceIsClient, FamilyActive, InterestedInDns) is { } answer)
            {
                if (!sourceIsClient && Sites.Enabled && runtime.ClientIps.Contains(answer.Client))
                    Sites.Learn(destinationMac,answer.Host,answer.Addresses,Environment.TickCount64);
                if (ActiveProfile(answer.Host) != null)
                    Interlocked.Increment(ref _dnsMatches);
                if (!sourceIsClient && FamilyActive && FamilyDomains.Current.Matches(answer.Host))
                {
                    // Only an answer correlated with this device and its resolver can trigger a block.
                    lock (_websiteAddressesGate)
                    {
                        if (FamilyActive && !_stopRequested && runtime.ClientIps.Contains(answer.Client))
                        {
                            try
                            {
                                foreach (var server in answer.Addresses.Where(ip => ip.AddressFamily == answer.Client.AddressFamily))
                                {
                                    ApplyMatchedFilter(destinationMac, answer.Client, server, FamilyDomains.Profile, answer.Host, "DNS / WFP");
                                }
                            }
                            catch (Exception ex) { _appError = "Could not apply app filter. " + ex.Message; }
                        }
                    }
                }
                else AppResolved?.Invoke(answer.Host, answer.Addresses);
            }

            // Best-effort domain reporting: only plaintext DNS queries visible in captured client frames.
            // HTTPS URLs, DoH/DoT and domains cached by the device cannot be reliably observed here.
            if (sourceIsClient && TryReadDnsQueryDomain(data, offset + 2, out var queriedDomain))
            {
                var method = LocalDnsFilter.Deny(queriedDomain, _visitRules) || Sites.Deny(sourceMac,queriedDomain) ? "DNS · Website rule"
                    : FamilyActive && FamilyDomains.Current.Matches(queriedDomain) ? "DNS · Family" : "DNS";
                RecordAttempt(sourceMac, runtime.LastKnownIp, queriedDomain, method, method == "DNS" ? "Observed" : "Rule match");
            }

            if(lan) return;
            // Per-client bandwidth is enforced with short directional WFP policer windows.
            // These are packet-drop limits (not queue-based shaping), so some protocols may retransmit.
            var packetBytes = data.Length;
            var isUpload = sourceIsClient;
            Sites.Charge(runtime.MacAddress, data.AsSpan(offset + 2), !isUpload, packetBytes, Environment.TickCount64);
            if (IsRateBlocked(runtime, isUpload, NetworkPolicy.RateCharge(data.AsSpan(offset+2),packetBytes))) return;
            lock (runtime.SampleGate)
            {
                if (ShouldBlock(runtime)) return;
                if (sourceIsClient)
                {
                    Interlocked.Add(ref runtime.SessionSentBytes, packetBytes);
                    Interlocked.Add(ref runtime.SessionUsedBytes, packetBytes);
                    Interlocked.Add(ref runtime.QuotaPeriodUsedBytes, packetBytes);
                    runtime.Pending.Add(DateTimeOffset.Now, true, packetBytes);
                    Interlocked.Add(ref _uploadBytes, packetBytes);
                }
                else
                {
                    Interlocked.Add(ref runtime.SessionReceivedBytes, packetBytes);
                    Interlocked.Add(ref runtime.SessionUsedBytes, packetBytes);
                    Interlocked.Add(ref runtime.QuotaPeriodUsedBytes, packetBytes);
                    runtime.Pending.Add(DateTimeOffset.Now, false, packetBytes);
                    Interlocked.Add(ref _downloadBytes, packetBytes);
                }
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

    internal static bool SessionExceeded(bool wifi,bool enabled,long limit,long used) =>
        wifi && enabled && limit>0 && used>=limit;

    private bool IsTotalQuotaExceeded() => SessionExceeded(_wifi,Volatile.Read(ref _totalQuotaEnabled)==1,
        Interlocked.Read(ref _totalQuotaBytes),Interlocked.Read(ref _sessionTotalBytes));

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
        // Policy priming must not open access before capture is ready.
        if (blocker == null || !IsRunning) return;
        lock (_policyGate)
        {
            var shouldBlock = ShouldBlock(runtime);
            // A disconnected phone no longer has an established downstream flow.
            // A stale outbound MAC block would also discard Windows DHCP replies
            // before GetTetheringClients can report its next association.
            var associated = !_wifi || Volatile.Read(ref _activeByMac).ContainsKey(runtime.MacAddress);
            var policy = NetworkPolicy.AssociationFilters(shouldBlock, associated, ref runtime.WasAllowed,
                false,false);
            try
            {
                blocker.SetClientFilters(runtime.MacAddress, policy);
                var active=Volatile.Read(ref _activeByMac).ContainsKey(runtime.MacAddress) && !shouldBlock;
                var ips=runtime.ClientIps;
                if(active && ips.Length==0 && (runtime.UploadRateBlocked==1 || runtime.DownloadRateBlocked==1 ||
                    runtime.Rate?.UpBlocked==true || runtime.Rate?.DownBlocked==true))
                    throw new InvalidOperationException($"Waiting for a client IP to enforce WAN speed for {runtime.MacAddress}.");
                blocker.SetRateFilters(runtime.MacAddress,ips,
                    active && (runtime.UploadRateBlocked==1 || runtime.Rate?.UpBlocked==true),
                    active && (runtime.DownloadRateBlocked==1 || runtime.Rate?.DownBlocked==true));
                if (!shouldBlock && associated) runtime.WasAllowed = true;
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

    internal static long RateToBytesPerSecond(double mbps)
    {
        if (!double.IsFinite(mbps) || mbps <= 0) return 0;
        return (long)Math.Clamp(mbps * 1_000_000d / 8d, 1d, long.MaxValue / 4d);
    }

    private bool IsRateBlocked(ClientRuntime runtime, bool isUpload, int packetBytes)
    {
        var group=runtime.Rate;
        if(runtime.ClientIps.Length==0) return false;
        if(group!=null && (isUpload ? group.UpBlocked : group.DownBlocked) && runtime.PolicyAttemptFailed==0) return true;
        if (IndividualRateBlocked(runtime,isUpload,packetBytes)) return true;
        if(group==null) return false;
        var blocked=group.Observe(isUpload,packetBytes,Environment.TickCount64,out var changed);
        if(changed) ApplyGroupRate(group);
        return blocked && runtime.PolicyAttemptFailed==0;
    }

    private void ApplyGroupRate(GroupRate group)
    {
        foreach(var member in Volatile.Read(ref _activeByMac).Values)
            if(ReferenceEquals(member.Rate,group)) ApplyPolicy(member);
    }

    private bool IndividualRateBlocked(ClientRuntime runtime,bool isUpload,int packetBytes)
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

    private void CaptureStopped(object sender, CaptureStoppedEventStatus status)
    {
        lock (_captureCallbacks)
            if (ReferenceEquals(sender, _device)) MeterFailed("Npcap: " + status);
    }

    private void MeterFailed(string reason)
    {
        if (_stopRequested) return;
        _failureMessage = reason;
        Volatile.Write(ref _running, 0);
    }

    private void BandwidthTimerTick(object? state) =>
        _tick.Run(UpdateBandwidth, error => MeterFailed("Bandwidth monitor: " + error.Message));

    private void UpdateBandwidth()
    {
        if (_stopRequested || !IsRunning) return;
        var tick = Environment.TickCount64;
        ApplySites(tick);
        foreach(var group in _activeRates)
        {
            if(!group.UpBlocked && !group.DownBlocked) continue;
            group.Observe(true,0,tick,out var upChanged);
            group.Observe(false,0,tick,out var downChanged);
            if(upChanged || downChanged) ApplyGroupRate(group);
        }
        if (tick >= Interlocked.Read(ref _nextAppCleanup))
        {
            Interlocked.Exchange(ref _nextAppCleanup, tick + 1000);
            _hello.Expire(tick);
            if (_blocker?.AppBlockCount > 0) CleanupApp();
        }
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
        _enforcementError = _runtimeByMac.Values
            .Select(r => r.PolicyError)
            .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));
    }

    private static (NetworkInterface Adapter, ICaptureDevice Device) ResolveCaptureDevice(string preferredNetworkInterfaceId)
    {
        // Npcap can be installed in native mode under System32\Npcap. Add that
        // directory explicitly before SharpPcap first resolves wpcap.dll/Packet.dll.
        // This matters when Npcap and older WinPcap-compatible DLLs coexist.
        PrepareNpcapDllSearchPath();

        // The singleton retains old handles after ICS reconfigures a NIC.
        SharpPcap.LibPcap.LibPcapLiveDeviceList devices;
        try { devices = SharpPcap.LibPcap.LibPcapLiveDeviceList.New(); }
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
        // Both modes must bind Npcap to the exact adapter protected by WFP.
        var requestedGuid = ExtractGuid(preferredNetworkInterfaceId);
        var requestedAdapter = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
            string.Equals(ExtractGuid(n.Id), requestedGuid, StringComparison.OrdinalIgnoreCase));
        if (requestedAdapter == null)
            throw new AdapterPendingException($"The sharing adapter '{preferredNetworkInterfaceId}' is no longer available.");
        if (requestedAdapter.OperationalStatus != OperationalStatus.Up)
            throw new AdapterPendingException($"The sharing adapter '{requestedAdapter.Name}' is not Up. Check the selected output and retry.");
        if (!requestedAdapter.GetIPProperties().UnicastAddresses.Any(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal)))
            throw new AdapterPendingException($"The sharing adapter '{requestedAdapter.Name}' has no IPv4 address yet. Wait for Windows ICS to configure it, refresh adapters, and retry.");
        var requestedDevice = devices.FirstOrDefault(d => !string.IsNullOrWhiteSpace(requestedGuid) &&
            string.Equals(ExtractGuid(d.Name), requestedGuid, StringComparison.OrdinalIgnoreCase));
        if (requestedDevice == null)
            throw new AdapterPendingException($"Npcap did not expose a capture device for target adapter '{requestedAdapter.Name}'. Verify Npcap is installed and restart the app as Administrator.");
        return (requestedAdapter, requestedDevice);
    }

    internal static int WifiCaptureScore(NetworkInterfaceType type, string name, string description, IEnumerable<IPAddress> addresses)
    {
        // A wired ICS adapter may retain the default sharing IP after switching modes.
        // Require a virtual Wi-Fi identity before considering any address.
        var direct = description.Contains("Wi-Fi Direct", StringComparison.OrdinalIgnoreCase) ||
            description.Contains("WiFi Direct", StringComparison.OrdinalIgnoreCase) ||
            description.Contains("Hosted Network Virtual Adapter", StringComparison.OrdinalIgnoreCase);
        if (!direct && !(type == NetworkInterfaceType.Wireless80211 &&
            name.StartsWith("Local Area Connection*", StringComparison.OrdinalIgnoreCase))) return 0;
        var ips = addresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork &&
            !a.Equals(IPAddress.Any) && !a.ToString().StartsWith("169.254.", StringComparison.Ordinal)).ToArray();
        if (ips.Length == 0) return direct ? 2 : 1; // Protect it now, wait for IPv4 before capture.
        return (direct ? 90 : 70) + (ips.Any(ip => ip.ToString() == "192.168.137.1") ? 120 : 0);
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

    private bool ShouldReportDomain(string mac, string domain) =>
        _visits.Accept(mac + "|" + domain, Environment.TickCount64);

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

    private readonly ConcurrentDictionary<string, string> _clientNames = new(StringComparer.OrdinalIgnoreCase);
    public string? GetClientName(string mac) => _clientNames.GetValueOrDefault(mac);

    // DHCP request, option 12. Only attribute a name to the transmitting client.
    internal static string? TryReadDhcpName(byte[] data, int ip) => ReadDhcp(data, ip, out _);
    private volatile string? _lastDhcp;
    public string? LastDhcp => _lastDhcp;

    internal static string? ReadDhcp(byte[] data, int ip, out string? message)
    {
        message = null;
        if (ip < 14 || ip > data.Length - 20 || data[ip + 9] != 17 || data[ip] >> 4 != 4) return null;
        var header = (data[ip] & 15) * 4;
        var udp = ip + header;
        if (header < 20 || udp > data.Length - 8 || (ReadU16(data, ip + 6) & 0x3fff) != 0) return null;
        var reply = ReadU16(data, udp) == 67 && ReadU16(data, udp + 2) == 68;
        if (!reply && (ReadU16(data, udp) != 68 || ReadU16(data, udp + 2) != 67)) return null;
        var boot = udp + 8;
        var end = udp + ReadU16(data, udp + 4);
        if (end < boot + 240 || end > data.Length || end > ip + ReadU16(data, ip + 2) ||
            data[boot] != (reply ? 2 : 1) || data[boot + 1] != 1 || data[boot + 2] != 6 ||
            (!reply && !data.AsSpan(boot + 28, 6).SequenceEqual(data.AsSpan(6, 6))) ||
            ReadU16(data, boot + 236) != 0x6382 || ReadU16(data, boot + 238) != 0x5363) return null;

        string? hostname = null;
        byte? kind = null;
        for (var i = boot + 240; i < end;)
        {
            var code = data[i++];
            if (code == 0) continue;
            // Publish only after validating the entire options list through END.
            if (code == 255)
            {
                message = (reply, kind) switch
                {
                    (false, 1) => "Discover", (false, 3) => "Request", (true, 2) => "Offer",
                    (true, 5) => "ACK", (true, 6) => "NAK", _ => null
                };
                return hostname;
            }
            if (i >= end) return null;
            var length = data[i++];
            if (i + length > end) return null;
            if (code == 53)
            {
                if (length != 1 || kind.HasValue) return null;
                kind = data[i];
            }
            if (!reply && code == 12 && length is > 0 and <= 253)
            {
                var name = System.Text.Encoding.ASCII.GetString(data, i, length).TrimEnd('.');
                hostname = name.Any(char.IsAsciiLetterOrDigit) &&
                    name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ? name : null;
            }
            i += length;
        }
        return null;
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
        lock (_lifecycle)
        {
            ++_generation;
            CloseCapture();
            var dns = RetireLocalDns();
            var classifier = Interlocked.Exchange(ref _classifier, null);
            if (dns != null || classifier != null)
                Cleanup(() => DrainHelpers(dns, classifier).WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult());
            _hello.Clear();
            var blocker = Interlocked.Exchange(ref _blocker, null);
            if (blocker != null) Cleanup(blocker.Dispose);
        }
    }

    private static async Task DrainHelpers(LocalDnsFilter? dns, NativeClassifier? classifier)
    {
        try
        {
            await Task.WhenAll(dns?.StopAsync() ?? Task.CompletedTask,
                classifier?.StopAsync() ?? Task.CompletedTask).ConfigureAwait(false);
        }
        catch (Exception error) { System.Diagnostics.Trace.TraceError(error.ToString()); }
    }

    private void Cleanup(Action release)
    {
        try { release(); }
        catch (Exception error)
        {
            _failureMessage ??= "Monitor cleanup: " + error.Message;
            System.Diagnostics.Trace.TraceError(error.ToString());
        }
    }

    private void CloseCapture()
    {
        _stopRequested = true;
        Volatile.Write(ref _running, 0);
        var timer = Interlocked.Exchange(ref _bandwidthTimer, null);
        // Timer.Dispose alone permits callbacks after WFP cleanup.
        if (timer != null) Cleanup(() => timer.DisposeAsync().AsTask().GetAwaiter().GetResult());

        ICaptureDevice? device;
        lock (_captureCallbacks)
        {
            device = _device;
            _device = null;
        }
        if (device == null) return;
        // SharpPcap can wait for its worker. Never join while holding the callback lock.
        Cleanup(() => device.OnCaptureStopped -= CaptureStopped);
        Cleanup(() => device.OnPacketArrival -= Device_OnPacketArrival);
        Cleanup(device.StopCapture);
        Cleanup(device.Dispose);
    }

    public void Dispose()
    {
        lock (_lifecycle)
        {
            _disposed = true;
            Stop();
        }
    }

    private sealed class ClientRuntime(string macAddress)
    {
        public string MacAddress { get; } = macAddress;
        public volatile IPAddress[] ClientIps = Array.Empty<IPAddress>();
        public string LastKnownIp = "";
        public int InternetEnabled;
        public volatile GroupRate? Rate;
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
        public readonly object SampleGate = new();
        public readonly PendingTraffic Pending = new();
        public volatile bool IsBlocked;
        public bool WasAllowed; // accessed under _policyGate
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
    private readonly Dictionary<string, ulong> _filterIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly record struct FilterPair(ulong Upload, ulong Download);
    private Dictionary<string, FilterPair> _websiteFilterIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private IntPtr _engine;
    private bool _started;

    private static readonly Guid InboundEthernetLayer = new("effb7edb-0055-4f9a-a231-4ff8131ad191");
    private static readonly Guid OutboundEthernetLayer = new("694673bc-d6db-4870-adee-0acdbdb7f4b2");
    private static readonly Guid MacRemoteAddressCondition = new("408f2ed4-3a70-4b4d-92a6-415ac20e2f12"); // FWPM_CONDITION_MAC_REMOTE_ADDRESS
    private static readonly Guid InterfaceIndexCondition = new("667fd755-d695-434a-8af5-d3835a1259bc");
    private static readonly Guid IpForwardV6Layer = new("7b964818-19c7-493a-b71f-832c3684d28c");
    private static readonly Guid IpForwardV4Layer = new("a82acc24-4ee1-4ee1-b465-fd1d25cb10a4"); // FWPM_LAYER_IPFORWARD_V4
    private static readonly Guid LocalAddressTypeCondition = new("cc31355c-3073-4ffb-a14f-79415cb1ead1");
    private static readonly Guid EtherTypeCondition = new("fd08948d-a219-4d52-bb98-1a5540ee7b4e");
    private static readonly Guid SourceAddressCondition = new("ae96897e-2e94-4bc9-b313-b27ee80e574d");
    private static readonly Guid DestinationAddressCondition = new("2d79133b-b390-45c6-8699-acaceaafed33"); // FWPM_CONDITION_IP_DESTINATION_ADDRESS
    private static readonly Guid DestinationInterfaceIndexCondition = new("35cf6522-4139-45ee-a0d5-67b80949d879");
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

        var name = Marshal.StringToHGlobalUni("RoutePilot temporary MAC sublayer");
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
            // Gate client unicast IP frames before ICS/NAT. Broadcast DHCP, ARP
            // and multicast neighbor discovery must work before approval.
            InTransaction(() =>
            {
                AddMacFilter(InboundEthernetLayer, null, "default deny IPv4", 0x0800);
                AddMacFilter(InboundEthernetLayer, null, "default deny IPv6", 0x86dd);
            });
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

    public void SetClientFilters(string macAddress, ClientFilterPolicy policy)
    {
        if (!TryParseMac(macAddress, out var bytes)) throw new ArgumentException("Invalid client MAC address.", nameof(macAddress));
        lock (_gate)
        {
            if (!_started || _engine == IntPtr.Zero) throw new InvalidOperationException("WFP block engine is not running.");
            var key = Convert.ToHexString(bytes);
            var inbound = key + "|permit";
            var outbound = key + "|block";
            if (_filterIds.ContainsKey(inbound) == policy.PermitInbound &&
                _filterIds.ContainsKey(outbound) == policy.BlockOutbound) return;

            // Publish IDs only after both directions have committed successfully.
            ulong permitId = 0, blockId = 0;
            InTransaction(() =>
            {
                permitId = UpdateDirection(inbound, policy.PermitInbound, InboundEthernetLayer, true);
                blockId = UpdateDirection(outbound, policy.BlockOutbound, OutboundEthernetLayer, false);
            });
            if (policy.PermitInbound) _filterIds[inbound] = permitId;
            else _filterIds.Remove(inbound);
            if (policy.BlockOutbound) _filterIds[outbound] = blockId;
            else _filterIds.Remove(outbound);

            ulong UpdateDirection(string id, bool needed, Guid layer, bool permit)
            {
                if (!_filterIds.TryGetValue(id, out var current))
                    return needed ? AddMacFilter(layer, bytes, id, permit: permit) : 0;
                if (needed) return current;
                var result = Native.FwpmFilterDeleteById0(_engine, current);
                if (result != 0 && result != 0x80320003)
                    throw new Win32Exception(unchecked((int)result), $"Could not remove filter {id}.");
                return 0;
            }
        }
    }

    /// <summary>Blocks IP destinations only for packets forwarded from the hotspot adapter. The rules are temporary WFP filters.</summary>
    public void SetBlockedWebsiteAddresses(IEnumerable<IPAddress> addresses)
    {
        var desired = addresses.Where(AppDnsTracker.PublicDestination)
            .Select(address => address.ToString())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        lock (_gate)
        {
            if (!_started || _engine == IntPtr.Zero) throw new InvalidOperationException("WFP block engine is not running.");

            if (desired.SetEquals(_websiteFilterIds.Keys)) return;
            var next = new Dictionary<string, FilterPair>(_websiteFilterIds, StringComparer.OrdinalIgnoreCase);
            // Keep both WFP and our handle map unchanged if any operation fails.
            InTransaction(() =>
            {
                foreach (var key in desired)
                    if (!next.ContainsKey(key)) next[key] = AddPair(IPAddress.Parse(key));
                foreach (var key in _websiteFilterIds.Keys.Where(key => !desired.Contains(key)))
                {
                    RemovePair(next[key]);
                    next.Remove(key);
                }
            });
            _websiteFilterIds = next;
        }
    }

    private Dictionary<SiteFlow,ulong> _siteIds = new();

    internal void SetSiteFlows(HashSet<SiteFlow> flows)
    {
        lock (_gate)
        {
            if (!_started || flows.SetEquals(_siteIds.Keys)) return;
            var next = new Dictionary<SiteFlow,ulong>(_siteIds);
            InTransaction(() =>
            {
                foreach (var (key,id) in _siteIds)
                {
                    if (flows.Contains(key)) continue;
                    var status = Native.FwpmFilterDeleteById0(_engine,id);
                    if (status != 0 && status != 0x80320003)
                        throw new Win32Exception(unchecked((int)status), "Unable to remove site limit.");
                    next.Remove(key);
                }
                foreach (var flow in flows)
                    if (!next.ContainsKey(flow))
                        next[flow] = AddWebsiteFilter(flow.Server,flow.Client,flow.Download);
            });
            _siteIds = next;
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

    // A client-supplied name must never create a network-wide destination block.
    private readonly Dictionary<(string Mac, IPAddress Client, IPAddress Server, string Profile), (FilterPair Id, long Until)> _app = new();
    internal int AppBlockCount { get { lock (_gate) return _app.Count; } }

    internal bool BlockApp(string mac, IPAddress client, IPAddress server, string profile, long now)
    {
        if (client.AddressFamily != server.AddressFamily || !AppDnsTracker.PublicDestination(server)) return false;
        lock (_gate)
        {
            if (!_started || _engine == IntPtr.Zero) return false;
            var key = (mac, client, server, profile);
            if (_app.TryGetValue(key, out var existing))
            {
                _app[key] = (existing.Id, now + 120000);
                return true;
            }
            if (_app.Count >= 512 || _app.Keys.Count(k => k.Mac == mac) >= 64)
                throw new InvalidOperationException("Temporary app filter limit reached.");
            FilterPair added = default;
            InTransaction(() => added = AddPair(server, client));
            _app[key] = (added, now + 120000);
            return true;
        }
    }

    internal void PruneApp(long now, Func<string, IPAddress, string, bool> active)
    {
        lock (_gate)
        {
            if (!_started || _engine == IntPtr.Zero) return;
            var expired = _app.Where(p => p.Value.Until <= now || !active(p.Key.Mac, p.Key.Client, p.Key.Profile)).ToArray();
            if (expired.Length == 0) return;
            InTransaction(() =>
            {
                foreach (var pair in expired) RemovePair(pair.Value.Id);
            });
            foreach (var pair in expired) _app.Remove(pair.Key);
        }
    }

    // IPFORWARD sees the shared interface on opposite sides for requests and replies.
    private FilterPair AddPair(IPAddress address, IPAddress? client = null) =>
        new(AddWebsiteFilter(address, client, false), AddWebsiteFilter(address, client, true));

    private void RemovePair(FilterPair pair)
    {
        foreach (var id in new[] { pair.Upload, pair.Download })
        {
            var result = Native.FwpmFilterDeleteById0(_engine, id);
            if (result != 0 && result != 0x80320003)
                throw new Win32Exception(unchecked((int)result), "Could not remove website filter.");
        }
    }

    // Only the rate filters sit below the LAN exemptions. Website and application
    // blocks retain priority 15. Soft permits cannot override other sublayers.
    internal void SetLocalPrefixes(TrafficScope scope)
    {
        lock(_gate) InTransaction(()=>{
            foreach(var (ip,bits) in scope.Local)
                foreach(var reverse in new[]{false,true}) AddWebsiteFilter(ip,null,reverse,bits);
        });
    }

    private readonly Dictionary<string,Dictionary<(IPAddress Ip,bool Reverse),ulong>> _rateIds=new();
    internal void SetRateFilters(string mac,IPAddress[] addresses,bool upload,bool download)
    {
        lock(_gate)
        {
            if (!_started || _engine == IntPtr.Zero) return;
            if(!_rateIds.TryGetValue(mac,out var old))
            {
                if(!upload && !download) return;
                old=new();
            }
            var next=new Dictionary<(IPAddress Ip,bool Reverse),ulong>();
            foreach(var ip in addresses)
            {
                if(upload) next[(ip,false)]=0;
                if(download) next[(ip,true)]=0;
            }
            if(next.Count==old.Count && next.Keys.All(old.ContainsKey)) return;
            InTransaction(()=>{
                foreach(var (key,id) in old)
                    if(!next.ContainsKey(key))
                    {
                        var rc=Native.FwpmFilterDeleteById0(_engine,id);
                        if(rc!=0 && rc!=0x80320003) throw new Win32Exception(unchecked((int)rc));
                    }
                foreach(var key in next.Keys.ToArray())
                    next[key]=old.TryGetValue(key,out var id) ? id : AddWebsiteFilter(key.Ip,key.Ip,key.Reverse,rate:true);
            });
            if(next.Count==0) _rateIds.Remove(mac); else _rateIds[mac]=next;
        }
    }

    private ulong AddWebsiteFilter(IPAddress address, IPAddress? client, bool reverse,int? prefix=null,bool rate=false)
    {
        var ipv6 = address.AddressFamily == AddressFamily.InterNetworkV6;
        var clientPointer = IntPtr.Zero;
        var maskPointer = IntPtr.Zero;
        var conditionArray = IntPtr.Zero;
        var name = Marshal.StringToHGlobalUni($"RoutePilot {(rate?"rate":prefix.HasValue?"LAN":"website")} {address}");
        var description = Marshal.StringToHGlobalUni("Interface-scoped forwarding and website policy.");
        try
        {
            var conditions = new List<FwpmFilterCondition0>
            {
                new()
                {
                    FieldKey = reverse ? DestinationInterfaceIndexCondition : SourceInterfaceIndexCondition,
                    MatchType = 0,
                    ConditionValue = new FwpConditionValue { Type = 3, UInt32 = _interfaceIndex } // FWP_UINT32
                }
            };
            if (client != null)
            {
                var source = client.GetAddressBytes();
                if (ipv6)
                {
                    clientPointer = Marshal.AllocHGlobal(16);
                    Marshal.Copy(source, 0, clientPointer, 16);
                }
                conditions.Add(new FwpmFilterCondition0
                {
                    FieldKey = reverse ? DestinationAddressCondition : SourceAddressCondition,
                    MatchType = 0,
                    ConditionValue = ipv6 ? new FwpConditionValue { Type = 11, Pointer = clientPointer } :
                        new FwpConditionValue { Type = 3, UInt32 = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(source) }
                });
            }
            if(!rate)
            {
                var bytes = address.GetAddressBytes();
                maskPointer = Marshal.AllocHGlobal(ipv6 ? 17 : Marshal.SizeOf<FwpV4AddressAndMask>());
                if (ipv6)
                {
                    Marshal.Copy(bytes,0,maskPointer,16);
                    if(prefix.HasValue) Marshal.WriteByte(maskPointer,16,(byte)prefix.Value);
                }
                else Marshal.StructureToPtr(new FwpV4AddressAndMask
                {
                    Address = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3],
                    Mask = uint.MaxValue << (32-(prefix??32))
                }, maskPointer, false);
                conditions.Add(new FwpmFilterCondition0
                {
                    FieldKey = reverse ? SourceAddressCondition : DestinationAddressCondition,
                    MatchType = 0,
                    ConditionValue = new FwpConditionValue { Type = ipv6 ? (prefix.HasValue?257u:11u) : 256u, Pointer = maskPointer }
                });
            }
            var size = Marshal.SizeOf<FwpmFilterCondition0>();
            conditionArray = Marshal.AllocHGlobal(size * conditions.Count);
            for (var i = 0; i < conditions.Count; i++)
                Marshal.StructureToPtr(conditions[i], IntPtr.Add(conditionArray, i * size), false);

            var filter = new FwpmFilter0
            {
                FilterKey = Guid.NewGuid(),
                DisplayData = new FwpmDisplayData0 { Name = name, Description = description },
                Flags = prefix.HasValue ? 0u : 0x00000008u,
                LayerKey = ipv6 ? IpForwardV6Layer : IpForwardV4Layer,
                SubLayerKey = _sublayerKey,
                Weight = new FwpValue { Type = 1, UInt8 = (byte)(rate?10:prefix.HasValue?14:15) },
                NumFilterConditions = (uint)conditions.Count,
                FilterCondition = conditionArray,
                Action = new FwpmAction0 { Type = prefix.HasValue?0x00001002u:0x00001001u }
            };
            var result = Native.FwpmFilterAdd0(_engine, ref filter, IntPtr.Zero, out var filterId);
            if (result != 0) throw new Win32Exception(unchecked((int)result), $"WFP rejected website filter for {address}.");
            return filterId;
        }
        finally
        {
            if (conditionArray != IntPtr.Zero) Marshal.FreeHGlobal(conditionArray);
            if (clientPointer != IntPtr.Zero) Marshal.FreeHGlobal(clientPointer);
            if (maskPointer != IntPtr.Zero) Marshal.FreeHGlobal(maskPointer);
            Marshal.FreeHGlobal(name);
            Marshal.FreeHGlobal(description);
        }
    }

    private ulong AddMacFilter(Guid layer, byte[]? mac, string label, ushort etherType = 0, bool permit = false)
    {
        var macPointer = IntPtr.Zero;
        var conditionArray = IntPtr.Zero;
        var name = Marshal.StringToHGlobalUni($"RoutePilot {label}");
        var description = Marshal.StringToHGlobalUni("Device access on the sharing adapter before Windows NAT.");
        try
        {
            var conditions = new List<FwpmFilterCondition0>
            {
                new() { FieldKey = InterfaceIndexCondition, ConditionValue = new() { Type = 3, UInt32 = _interfaceIndex } }
            };
            if (mac == null)
            {
                conditions.Add(new() { FieldKey = LocalAddressTypeCondition,
                    ConditionValue = new() { Type = 1, UInt8 = 0 } }); // FWP_UINT8, DlUnicast
                conditions.Add(new() { FieldKey = EtherTypeCondition,
                    ConditionValue = new() { Type = 2, UInt16 = etherType } });
            }
            else
            {
                macPointer = Marshal.AllocHGlobal(6);
                Marshal.Copy(mac, 0, macPointer, 6);
                conditions.Add(new() { FieldKey = MacRemoteAddressCondition,
                    ConditionValue = new() { Type = 18, Pointer = macPointer } });
            }

            var size = Marshal.SizeOf<FwpmFilterCondition0>();
            conditionArray = Marshal.AllocHGlobal(size * conditions.Count);
            for (var i = 0; i < conditions.Count; i++)
                Marshal.StructureToPtr(conditions[i], IntPtr.Add(conditionArray, i * size), false);

            var filter = new FwpmFilter0
            {
                FilterKey = Guid.NewGuid(),
                DisplayData = new FwpmDisplayData0 { Name = name, Description = description },
                Flags = permit ? 0u : 0x00000008u, // Soft permit leaves other sublayers in control.
                LayerKey = layer,
                SubLayerKey = _sublayerKey,
                Weight = new FwpValue { Type = 1, UInt8 = permit ? (byte)8 : (byte)0 },
                NumFilterConditions = (uint)conditions.Count,
                FilterCondition = conditionArray,
                Action = new FwpmAction0 { Type = permit ? 0x00001002u : 0x00001001u }
            };
            var result = Native.FwpmFilterAdd0(_engine, ref filter, IntPtr.Zero, out var filterId);
            if (result != 0) throw new Win32Exception(unchecked((int)result), $"WFP rejected MAC filter {label}.");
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
            _rateIds.Clear();
            _filterIds.Clear();
            _websiteFilterIds.Clear();
            _siteIds.Clear();
            _app.Clear();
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
        [FieldOffset(8)] public byte UInt8;
        [FieldOffset(8)] public ushort UInt16;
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

public sealed class SiteVisitDetectedEventArgs(string macAddress, string ipAddress, string domain, DateTime timestampUtc, string method = "DNS", string outcome = "Observed") : EventArgs
{
    public string Method { get; } = method;
    public string Outcome { get; } = outcome;
    public string MacAddress { get; } = macAddress;
    public string IpAddress { get; } = ipAddress;
    public string Domain { get; } = domain;
    public DateTime TimestampUtc { get; } = timestampUtc;
}
