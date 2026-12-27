using HotspotManager.Engine;

static void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
}

static TrafficSample Sample(string key, long down, long up) =>
    new(key, "", key, down, up, DateTimeOffset.UtcNow);

var folder = Directory.CreateTempSubdirectory();
try
{
    var file = Path.Combine(folder.FullName, "state.json");
    var engine = new TrafficEngine(file);
    engine.SetDeviceQuota("a", 100, true);
    Check(engine.GetDevice("a")?.InternetEnabled == false, "New device policy must default OFF");
    engine.SetDeviceInternetEnabled("a", true);
    engine.SetDeviceBandwidth("new-device", 4, 2);
    Check(engine.GetDevice("new-device")?.InternetEnabled == false, "Bandwidth does not authorize a device");
    engine.ResetDeviceSession("new-device");
    Check(engine.GetDevice("new-device")?.InternetEnabled == false, "Session reset does not authorize a device");
    engine.SetTotalQuota(60, true);
    int devices = 0, totals = 0;
    engine.DeviceBlockRequested += (_, _) => devices++;
    engine.TotalQuotaReached += (_, _) => totals++;
    engine.ProcessBatch(new[] { Sample("a", 30, 10), Sample("b", 20, 0) },
        new Dictionary<string, long> { ["a"] = 60 });
    Check(engine.SessionTotalBytes == 60 && engine.GetDevice("a")?.QuotaUsedBytes == 100, "Cycle totals");
    Check(devices == 1 && totals == 1, "Threshold notifications");
    var stamp = DateTime.UtcNow.AddDays(-1);
    File.SetLastWriteTimeUtc(file, stamp);
    var before = File.GetLastWriteTimeUtc(file);
    engine.ProcessSample(Sample("a", 0, 0));
    Check(File.GetLastWriteTimeUtc(file) == before && engine.GetDevice("a")?.DownloadKbps == 0, "Idle tick");
    var restored = new TrafficEngine(file);
    Check(restored.GetDevice("a")?.InternetEnabled == true && restored.GetDevice("b")?.InternetEnabled == false &&
        restored.GetDevice("new-device")?.InternetEnabled == false, "Approval persists and traffic discovery stays OFF");
    Check(restored.LifetimeTotalBytes == 60 && restored.GetDevice("a")?.QuotaUsedBytes == 100, "Reload");
    restored.RemoveDevice("a");
    restored.SetDeviceQuota("a", 100, true);
    Check(restored.GetDevice("a")?.InternetEnabled == false, "Deleted device needs new approval");
    engine.ProcessSample(Sample("a", long.MaxValue, 1));
    Check(engine.LifetimeTotalBytes == long.MaxValue && devices == 1 && totals == 1, "Overflow / duplicate events");
    Console.WriteLine("Traffic checks passed");
}
finally { folder.Delete(true); }

var bucket = new RateBudget();
bucket.Configure(100000, 0);
Check(!bucket.Observe(0, 15000) && bucket.Blocked, "Burst budget");
bucket.Configure(100000, 25);
Check(bucket.Observe(50, 1000) && bucket.Blocked, "Refresh must not clear debt");
Check(!bucket.Observe(125, 0) && !bucket.Blocked, "Idle reopening");
bucket.Configure(0, 126);
Check(!bucket.Observe(127, int.MaxValue) && !bucket.Blocked, "Unlimited");
bucket.Configure(1250, 0);
Check(!bucket.Observe(0, 1600) && bucket.Blocked && bucket.Observe(200, 0), "Low rates");
Check(NetworkPolicy.TryRate("1,5", out var mbps) && mbps == 1.5m && !NetworkPolicy.TryRate("1,2.3", out _), "Decimal rates");
Check(NetworkPolicy.Hosts("www.example.org").SequenceEqual(NetworkPolicy.Hosts("example.org")), "Domain variants");
var facebook = NetworkPolicy.Hosts("facebook.com");
foreach (var alias in new[] { "WWW.Facebook.com", "m.facebook.com", "mobile.facebook.com", "web.facebook.com" })
    Check(NetworkPolicy.Hosts(alias).SequenceEqual(facebook), $"Facebook alias {alias}");
foreach (var endpoint in new[] { "facebook.com", "www.facebook.com", "graph.facebook.com", "b-graph.facebook.com",
    "b-graph-fallback.facebook.com", "b-api.facebook.com", "gateway.facebook.com", "edge-mqtt.facebook.com" })
    Check(facebook.Contains(endpoint), $"Missing Facebook endpoint {endpoint}");
Check(facebook.Distinct().Count() == facebook.Length && facebook.All(host =>
    host == "facebook.com" || host.EndsWith(".facebook.com", StringComparison.Ordinal)), "Facebook scope");
foreach (var other in new[] { "notfacebook.com", "facebook.com.example.org", "graph.facebook.com", "instagram.com" })
    Check(NetworkPolicy.Hosts(other).SequenceEqual(new[] { other, "www." + other }), $"Rule scope {other}");
var supplemented = NetworkPolicy.SupplementIPv4(["fe80::1"], ["192.168.137.20"]);
Check(NetworkPolicy.ApprovedSources([new("allowed", supplemented), new("new", ["192.168.137.21"])],
    mac => mac == "allowed").Single().ToString() == "192.168.137.20", "Missing Wi-Fi IPv4 recovered for approved device only");
Check(NetworkPolicy.SupplementIPv4(["192.168.137.11"], ["192.168.137.20"]).Single() == "192.168.137.11",
    "Never replace a reported IPv4 with a stale neighbor entry");
Check(NetworkPolicy.SupplementIPv4([], ["192.168.137.2", "192.168.137.3"]).Count == 0,
    "Do not guess between two neighbor addresses");
Check(NetworkPolicy.ApprovedSources([new("allowed", supplemented), new("new", ["192.168.137.20"])],
    mac => mac == "allowed").Length == 0, "Conflicting IP stays blocked");
var approved = NetworkPolicy.ApprovedSources([
    new("known", ["192.168.137.2", "2001:db8::2", "192.168.137.4", "::ffff:192.168.137.2"]),
    new("new", ["192.168.137.3", "192.168.137.4", "fe80::1"])
], mac => mac == "known");
Check(approved.ToHashSet().SetEquals(new[] { System.Net.IPAddress.Parse("192.168.137.2"),
    System.Net.IPAddress.Parse("2001:db8::2") }), "Only unambiguous approved sources");
Check(NetworkPolicy.ApprovedSources([new("new", ["192.168.137.3"])], _ => false).Length == 0,
    "Unknown device forwarding not permitted");
if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("CHECK_WFP") == "1")
{
    // Documentation-only destinations on an unused interface. No live client traffic.
    using var wfp = new WfpMacBlockManager(2147483646);
    wfp.Start();
    wfp.EnableDefaultDenyForwarding();
    wfp.EnableDefaultDenyForwarding();
    wfp.SetApprovedForwardingSources([System.Net.IPAddress.Parse("192.0.2.2"), System.Net.IPAddress.Parse("2001:db8::2")]);
    wfp.SetApprovedForwardingSources([System.Net.IPAddress.Parse("192.0.2.3")]);
    wfp.SetApprovedForwardingSources([]);
    const string mac = "02:00:00:00:00:99";
    wfp.SetBlocked(mac, true, false);
    wfp.SetBlocked(mac, false, true);
    wfp.SetBlocked(mac, false, false);
    wfp.SetBlockedWebsiteAddresses([System.Net.IPAddress.Parse("192.0.2.1"), System.Net.IPAddress.Parse("2001:db8::1")]);
    wfp.SetBlockedWebsiteAddresses([]);
    Console.WriteLine("Windows filter registration and cleanup passed");
}
