using System.Net.NetworkInformation;
using System.Net;
using System.Net.Sockets;
using HotspotManager.Services;
using HotspotManager.Engine;

if (args is ["--native", var nativeRoot])
{
    await NativeChecks.Run(Path.GetFullPath(nativeRoot));
    return;
}

if (args is ["--test-pipes"])
{
    Console.Error.Write(new string('e', 131072));
    Console.Write("finished");
    return;
}
if (args is ["--test-stall"]) { await Task.Delay(15000); return; }
if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "TrafficChecks")
{
    Check(await SystemCommand.ReadAsync(new(Environment.ProcessPath!, "--test-pipes"), TimeSpan.FromSeconds(8)) == "finished",
        "Concurrent output streams");
    try
    {
        await SystemCommand.ReadAsync(new(Environment.ProcessPath!, "--test-stall"), TimeSpan.FromMilliseconds(500));
        throw new Exception("Deadline missing");
    }
    catch (TimeoutException) { }
    foreach (bool cancel in new[]{false,true})
    {
        using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--test-stall")
        {
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardInput=true, RedirectStandardOutput=true
        })!;
        using var end = new CancellationTokenSource();
        if (cancel) end.CancelAfter(250);
        try
        {
            await NativeClassifier.ExchangeAsync(child, cancel?new string('x',262144):null, end.Token,cancel?8000:300)
                .WaitAsync(TimeSpan.FromSeconds(5));
            throw new Exception("Stalled classifier responded");
        }
        catch(OperationCanceledException) { }
        finally
        {
            if(!child.WaitForExit(2500)) { child.Kill(); throw new Exception("Stalled classifier left running"); }
        }
    }
    for (var i=0;i<8;i++)
    {
        using var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--test-stall")
        {
            UseShellExecute=false, RedirectStandardInput=true, RedirectStandardOutput=true
        })!;
        // PipeStream.CanRead and CanWrite describe direction even after disposal.
        static System.Runtime.InteropServices.SafeHandle Handle(Stream stream) => stream switch
        {
            System.IO.Pipes.PipeStream pipe => pipe.SafePipeHandle,
            FileStream file => file.SafeFileHandle,
            _ => throw new Exception("Unexpected process stream type "+stream.GetType())
        };
        var input=Handle(child.StandardInput.BaseStream);
        var output=Handle(child.StandardOutput.BaseStream);
        await NativeClassifier.CloseChildAsync(child).WaitAsync(TimeSpan.FromSeconds(4));
        if (!child.HasExited || !input.IsClosed || !output.IsClosed)
            throw new Exception("Classifier shutdown left a child or redirected pipe open");
    }
    Console.WriteLine("Process pipe pressure, timeout, repeated child and stream cleanup checks passed");
}
{
    var empty=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
    for(int n=0;n<50;n++)
    {
        using var classifier = new NativeClassifier((_,_,_,_,_,_,_)=>throw new Exception("Unexpected match"),empty);
        classifier.Submit("sample.example","fixture",IPAddress.Loopback,IPAddress.Loopback);
        if (n==0) await Task.Delay(100);
        var stopped=classifier.StopAsync();
        classifier.Dispose();
        if(!ReferenceEquals(stopped,classifier.StopAsync()))throw new Exception("Duplicate classifier shutdown");
        await stopped.WaitAsync(TimeSpan.FromSeconds(2));
    }
    Console.WriteLine("50 classifier shutdown and retry cancellation cycles passed");
}
await CaptureLifecycleChecks.Run();
GroupChecks.Run();
DuplexChecks.Run();
RuleChecks.Run();
{
    var visits = new VisitWindow();
    Check(visits.Accept("A", 0) && !visits.Accept("a", 29999) && visits.Accept("a", 30000), "Visit expiry");
    for (int i = 0; i < 100000; i++) Check(visits.Accept(i.ToString(), 30001), "Visit burst");
    Check(!visits.Accept("99999", 30001) && visits.Accept("0", 30001), "Bounded domain window");
    int accepted = 0;
    Parallel.For(0, 256, _ => { if (visits.Accept("parallel", 31000)) Interlocked.Increment(ref accepted); });
    Check(accepted == 1, "Concurrent visit deduplication");

    var tick = new MonitorTick();
    int calls = 0, errors = 0;
    tick.Run(() => {
        calls++;
        tick.Run(() => calls++, _ => errors++);
        throw new IOException("simulated timer failure");
    }, _ => errors++);
    tick.Run(() => calls++, _ => errors++);
    Check(calls == 2 && errors == 1, "Timer overlap and recovery");

    using var meter = new L2HotspotTrafficMonitor();
    var kind = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    var type = meter.GetType();
    var capture = System.Reflection.DispatchProxy.Create<SharpPcap.ICaptureDevice, FakeCapture>();
    type.GetField("_device", kind)!.SetValue(meter, capture);
    type.GetField("_running", kind)!.SetValue(meter, 1);
    void Stopped(object source) => type.GetMethod("CaptureStopped", kind)!.Invoke(meter,
        [source, SharpPcap.CaptureStoppedEventStatus.ErrorWhileCapturing]);
    Stopped(new object());
    Check(meter.IsRunning, "Stale capture event");
    Stopped(capture);
    Check(!meter.IsRunning && meter.FailureMessage?.Contains("Npcap") == true, "Unexpected capture loss");
    meter.Stop();
    meter.Stop();
    Console.WriteLine("100000 visits, bounded timer and simulated capture loss passed");
}
Check(NetworkHealth.Conflicts([("a","10.0.0.1"),("A","10.0.0.1"),("b","—")]).Length==0,"Duplicate observation");
Check(NetworkHealth.Conflicts([("a","10.0.0.2"),("b","10.0.0.2")]).Single()=="10.0.0.2","IP conflict");
Check(NetworkHealth.Statistics([10,null,14,10]) is { Jitter:4,Loss:25 },"Loss and jitter");
Check(new HealthSample(true,true,true,true,true,null,false).Condition==NetworkCondition.Online,"ICMP refusal alone is not an outage");
Check(new HealthSample(true,true,false,true,false).Condition==NetworkCondition.SourceDown,"Source failure");
Check(new HealthSample(true,true,true,true,true,false).Condition==NetworkCondition.DnsError,"DNS failure");

static void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
}

static TrafficSample Sample(string key, long down, long up) =>
    new(key, "", key, down, up, DateTimeOffset.UtcNow);

{
    var root = Directory.CreateTempSubdirectory("rp-meter-");
    try
    {
        var traffic = Path.Combine(root.FullName, MeterCheckpoint.Traffic);
        var quota = Path.Combine(root.FullName, MeterCheckpoint.Quota);
        var meter = new TrafficEngine(traffic);
        meter.ProcessSample(Sample("A", 30, 20));
        File.WriteAllText(quota, "50");
        meter.ProcessBatch([Sample("A", 20, 10)], null, persist: false);
        try
        {
            MeterCheckpoint.Save(root.FullName, meter.WriteMeterSnapshot, _ => throw new IOException("interrupted"));
            throw new Exception("Failed quota write accepted");
        }
        catch (IOException) { }
        MeterCheckpoint.Recover(root.FullName);
        Check(new TrafficEngine(traffic).LifetimeTotalBytes == 50 && File.ReadAllText(quota) == "50",
            "Unpublished counters must stay invisible");
        File.Delete(quota);
        Directory.CreateDirectory(quota); // Force the second move to fail after publication.
        try
        {
            MeterCheckpoint.Save(root.FullName, meter.WriteMeterSnapshot, path => MeterCheckpoint.Write(path,"80"));
            throw new Exception("Blocked move accepted");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        Directory.Delete(quota);
        MeterCheckpoint.Recover(root.FullName);
        Check(new TrafficEngine(traffic).LifetimeTotalBytes == 80 && File.ReadAllText(quota) == "80",
            "Published pair must recover after interruption");
        File.WriteAllText(quota, "0");
        MeterCheckpoint.Recover(root.FullName);
        Check(File.ReadAllText(quota) == "0", "Recovery must not undo a later reset");
        Console.WriteLine("Interrupted meter snapshot and repeated recovery passed");
    }
    finally { root.Delete(true); }
}

{
    var table = new byte[4 + 5 * 24];
    BitConverter.GetBytes(5).CopyTo(table, 0);
    void Row(int row, int index, string ip, int type)
    {
        var pos = 4 + row * 24;
        BitConverter.GetBytes(index).CopyTo(table, pos);
        table[pos+4] = 6;
        table[pos+8] = 2;
        IPAddress.Parse(ip).GetAddressBytes().CopyTo(table, pos+16);
        table[pos+20] = (byte)type;
    }
    Row(0, 7, "192.168.137.44", 3);
    Row(1, 8, "192.168.137.22", 3);
    Row(2, 7, "192.168.137.1", 4);
    Row(3, 7, "192.168.137.4", 2);
    Row(4, 7, "192.168.1.19", 4);
    var peers = AdapterNeighbors.Parse(table, 7, [(IPAddress.Parse("192.168.137.1"),24), (IPAddress.Parse("192.168.1.201"),24)]);
    Check(peers.Select(pair=>pair.Ip).SequenceEqual(["192.168.137.44","192.168.1.19"]), "Adapter and subnet isolation");
    Console.WriteLine("Adapter neighbor isolation passed");
}

// SharpPcap exposes the exception type but keeps its constructors internal.
static SharpPcap.PcapException CaptureError(string message) =>
    (SharpPcap.PcapException)Activator.CreateInstance(typeof(SharpPcap.PcapException),
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
        null, [message], null)!;

var attempts = 0;
var delays = 0;
Task CountDelay(int ms)
{
    Check(ms == 1000, "Wait one second between capture attempts");
    delays++;
    return Task.CompletedTask;
}
await L2HotspotTrafficMonitor.RetryAdapterAsync(() =>
{
    attempts++;
    if (attempts == 1) throw new L2HotspotTrafficMonitor.AdapterPendingException("Waiting for IPv4");
    if (attempts == 2) throw CaptureError("Network interface was not found. (2150891563)");
}, CountDelay);
Check(attempts == 3 && delays == 2, "Retry missing Ethernet interface and stop after recovery");
delays = 0;
try
{
    await L2HotspotTrafficMonitor.RetryAdapterAsync(() => throw CaptureError("2150891563"), CountDelay);
    throw new InvalidOperationException("Persistent capture failure must propagate");
}
catch (SharpPcap.PcapException) { Check(delays == 10, "Limit retries during ICS startup"); }
delays = 0;
try
{
    await L2HotspotTrafficMonitor.RetryAdapterAsync(() => throw CaptureError("Access denied"), CountDelay);
    throw new InvalidOperationException("Permission failure must propagate");
}
catch (SharpPcap.PcapException) { Check(delays == 0, "Permission errors do not retry"); }
Console.WriteLine("Ethernet startup checks passed");

var wired = new HotspotManager.Models.AdapterRow { Name = "LEGION", NetworkType = "Ethernet", Status = "Up", IPv4 = "192.168.1.160" };
Check(EthernetAddressService.IsCandidate(wired), "Static wired gateway");
wired.Description = "Bluetooth Device (Personal Area Network)";
Check(!EthernetAddressService.IsCandidate(wired), "Bluetooth PAN can report Ethernet");
wired.Description = "";
wired.IPv4 = "169.254.23.224";
Check(!EthernetAddressService.IsCandidate(wired), "Link-local address cannot be advertised as gateway");
wired.IPv4 = "192.168.1.160";
wired.DhcpEnabled = true;
Check(!EthernetAddressService.IsCandidate(wired), "DHCP lease is not a static gateway");
var gateway = EthernetAddressService.ParseGateway(" 192.168.1.160 ");
foreach (var invalid in new[] { "", "127.0.0.1", "1.1", "192.168.1.256", "0.0.0.0", "224.0.0.1", "169.254.1.4", "::1" })
{
    bool rejected = false;
    try { EthernetAddressService.ParseGateway(invalid); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected, "Invalid gateway accepted: " + invalid);
}
Check(EthernetAddressService.NetworkPrefix(gateway, 24, [(IPAddress.Parse("192.168.2.30"), 24)]) == "192.168.1.0/24",
    "Ethernet gateway retains the client subnet");
Check(EthernetAddressService.NetworkPrefix(gateway, 25, []) == "192.168.1.128/25", "Respect the Ethernet prefix length");
foreach (var conflict in new[] { ("192.168.1.30", 24), ("192.168.2.30", 16), ("192.168.1.193", 26) })
{
    try
    {
        EthernetAddressService.NetworkPrefix(gateway, 24, [(IPAddress.Parse(conflict.Item1), conflict.Item2)]);
        throw new Exception("Expected an overlap error");
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains("overlaps")) { }
}
Console.WriteLine("Static gateway subnet checks passed");
var fixedPlan = new EthernetAddressService.LanPlan(7, IPAddress.Parse("192.168.1.160"), 24, false);
EthernetAddressService.CheckFixedAddress(fixedPlan, fixedPlan);
var defaultIp = IPAddress.Parse("192.168.137.1");
var drift = EthernetAddressService.Inspect("test",7,fixedPlan.Address,false,[new(defaultIp,24)],[]);
Check(new EngineSettings() is { InterfaceLanguage: "en", InterfaceTheme: "redwood", StartOnLogon: true,
    StartInTray: false, FetchSiteIcons: true, RestoreRouting: true, CloseToTray: true, RecoverIcsGateway: true },
    "First-run preferences");
Check(new EngineSettings().RecoverIcsGateway && !EthernetAddressService.CanRecover(false,fixedPlan,drift) &&
    EthernetAddressService.CanRecover(true,fixedPlan,drift), "Gateway recovery is opt-in");
foreach (var unsafePlan in new[] {
    drift with { Index = 8 }, drift with { Address = defaultIp },
    EthernetAddressService.Inspect("test",7,fixedPlan.Address,true,[new(defaultIp,24)],[]),
    EthernetAddressService.Inspect("test",7,fixedPlan.Address,false,[new(defaultIp,24)],[defaultIp]),
    EthernetAddressService.Inspect("test",7,fixedPlan.Address,false,[new(IPAddress.Parse("10.1.2.3"),24)],[]) })
    Check(!EthernetAddressService.CanRecover(true,fixedPlan,unsafePlan),"Preserve manual and unrelated routes");
var existingGateway = fixedPlan with { Address = IPAddress.Parse("192.168.1.201") };
Check(!existingGateway.RequiresConfiguration(true), "Attach to matching ICS without rewriting the static gateway");
Check(existingGateway.RequiresConfiguration(false), "Check gateway after fresh ICS startup");
Check((existingGateway with { NeedsChange = true }).RequiresConfiguration(true), "Apply a confirmed gateway change on matching ICS");
foreach (var changed in new[] { fixedPlan with { Index = 9 }, fixedPlan with { Prefix = 25 },
    fixedPlan with { Address = IPAddress.Parse("192.168.137.1") }, fixedPlan with { NeedsChange = true } })
{
    bool rejected = false;
    try { EthernetAddressService.CheckFixedAddress(fixedPlan, changed); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected, "Reject ICS address drift");
}

var manualLan = new EthernetAddressService.AddressEntry(existingGateway.Address, 24);
var autoLan = new EthernetAddressService.AddressEntry(IPAddress.Parse("192.168.137.1"), 24);
var linkLocal = new EthernetAddressService.AddressEntry(IPAddress.Parse("169.254.23.224"), 16, true);
EthernetAddressService.LanPlan InspectLan(EthernetAddressService.AddressEntry[] entries, IPAddress[] routes) =>
    EthernetAddressService.Inspect("LEGION", 7, existingGateway.Address, false, entries, routes);
Check(InspectLan([autoLan, manualLan, linkLocal], []) == existingGateway, "Keep selected static address alongside temporary ICS and APIPA addresses");
Check(InspectLan([manualLan, autoLan], []) == existingGateway, "ICS alias order must not matter");
Check(InspectLan([autoLan, linkLocal], []).NeedsChange, "Restore the requested gateway if Windows replaced it");
Check(InspectLan([manualLan, manualLan], []) == existingGateway, "Ignore repeated address entries");
var transientReads = 0;
var settled = await EthernetAddressService.WaitForPlanAsync(() => ++transientReads == 1
    ? InspectLan([manualLan], [IPAddress.Parse("192.168.1.1"), IPAddress.Parse("192.168.1.2")])
    : InspectLan([autoLan, manualLan], []), _ => Task.CompletedTask);
Check(transientReads == 2 && settled == existingGateway, "Retry transient duplicate routes during ICS startup");
foreach (var extra in new[] { manualLan with { Address = IPAddress.Parse("192.168.1.22") }, linkLocal with { AutomaticLinkLocal = false } })
{
    try
    {
        InspectLan([manualLan, extra], []);
        throw new Exception("Must protect unrelated static addresses");
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains(extra.Address.ToString()) && ex.Message.Contains("LEGION")) { }
}
Console.WriteLine("Multi-address ICS rebind checks passed");

var staging = Directory.CreateTempSubdirectory();
try
{
    var downloadPath = Path.Combine(staging.FullName, "package.download");
    var verifiedPath = Path.Combine(staging.FullName, "verified.exe");
    File.WriteAllText(downloadPath, "test installer");
    var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(downloadPath)));
    await GitHubUpdateService.VerifyAndMoveAsync(downloadPath, verifiedPath, digest, default);
    Check(File.Exists(verifiedPath) && !File.Exists(downloadPath), "Windows can rename the verified installer");
    File.Delete(verifiedPath);
    File.WriteAllText(downloadPath, "changed");
    try { await GitHubUpdateService.VerifyAndMoveAsync(downloadPath, verifiedPath, digest, default); }
    catch (InvalidDataException) { }
    Check(!File.Exists(verifiedPath), "Reject changed installer");
}
finally { staging.Delete(true); }

Check(GitHubUpdateService.IsNewerVersion("v1.0.13", "1.0.12"), "Updater detects a newer GitHub release");
Check(!GitHubUpdateService.IsNewerVersion("v1.0.12", "1.0.12"), "Updater ignores the installed version");
Check(!GitHubUpdateService.IsNewerVersion("not-a-version", "1.0.12"), "Updater rejects malformed release tags");
await TransferChecks.Run();
Console.WriteLine("GitHub updater version checks passed");

var folder = Directory.CreateTempSubdirectory();
try
{
    var bad = Path.Combine(folder.FullName, "damaged.json");
    const string invalid = """{"Devices":{"first":{"InternetEnabled":true},"broken":null}}""";
    File.WriteAllText(bad, invalid);
    var damaged = new TrafficEngine(bad);
    Check(damaged.LoadFailed && damaged.Devices.Count == 0, "Never load a partial approval list");
    damaged.ClearDevices();
    Check(File.ReadAllText(Directory.GetFiles(folder.FullName,"*.invalid").Single()) == invalid,
        "Corrupt state preserved before saving defaults");
    var accessPath = Path.Combine(folder.FullName, "access-test.json");
    File.WriteAllText(accessPath, """{"Devices":{"phone":{"InternetEnabled":true},"tablet":{"InternetEnabled":false}}}""");
    var migratedAccess = new TrafficEngine(accessPath);
    Check(migratedAccess.GetDevice("phone")?.InternetEnabled == true, "Keep existing permission on upgrade");
    File.Delete(accessPath);
    var noTraffic = new TrafficEngine(accessPath);
    Check(noTraffic.EnsureDevice("PHONE").InternetEnabled && !noTraffic.EnsureDevice("tablet").InternetEnabled &&
        !noTraffic.EnsureDevice("new").InternetEnabled, "Recover approvals separately and block unknown devices");
    noTraffic.SetDeviceInternetEnabled("phone", false);
    noTraffic.SetDeviceInternetEnabled("tablet", true);
    File.WriteAllText(accessPath, invalid);
    var brokenTraffic = new TrafficEngine(accessPath);
    Check(brokenTraffic.LoadFailed && !brokenTraffic.EnsureDevice("phone").InternetEnabled &&
        brokenTraffic.EnsureDevice("tablet").InternetEnabled && !brokenTraffic.EnsureDevice("first").InternetEnabled,
        "Corrupted counters cannot grant or revoke saved permissions");
    brokenTraffic.RemoveDevice("tablet");
    File.Delete(accessPath);
    var afterRemoval = new TrafficEngine(accessPath);
    Check(!afterRemoval.EnsureDevice("tablet").InternetEnabled, "Removal revokes independent approval");
    afterRemoval.SetDeviceInternetEnabled("again", true);
    afterRemoval.ClearDevices();
    File.Delete(accessPath);
    Check(!new TrafficEngine(accessPath).EnsureDevice("again").InternetEnabled, "Clear revokes independent approvals");
    var blockedWrite = new TrafficEngine(accessPath);
    Directory.CreateDirectory(accessPath + ".access.json.tmp");
    try { blockedWrite.SetDeviceInternetEnabled("unwritten",true); throw new Exception("Access storage failure ignored"); }
    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }
    Check(!blockedWrite.EnsureDevice("unwritten").InternetEnabled, "Failed save must roll back an approval");

    var stale = Path.Combine(folder.FullName, "stale.json");
    var permissions = stale + ".access.json";
    File.WriteAllText(stale, """{"Devices":{"old":{"InternetEnabled":true}}}""");
    File.WriteAllText(permissions, "{");
    var damagedAccess = new TrafficEngine(stale);
    Check(damagedAccess.LoadFailed && !damagedAccess.EnsureDevice("old").InternetEnabled &&
        File.ReadAllText(permissions) == "{", "A corrupt list must not revive legacy approvals");
    damagedAccess.SetDeviceInternetEnabled("chosen", true);
    File.Copy(permissions, permissions + ".tmp");
    File.Copy(permissions, permissions + ".bak");
    File.Delete(permissions);
    var missing = new TrafficEngine(stale);
    Check(missing.LoadFailed && !missing.EnsureDevice("chosen").InternetEnabled,
        "Missing independent permissions must not fall back to counters or temporary files");
    File.WriteAllText(permissions, """{"Allowed":[]}""");
    var denied = new TrafficEngine(stale);
    Check(!denied.LoadFailed && !denied.EnsureDevice("chosen").InternetEnabled,
        "An explicit empty list overrides an older counter snapshot");
    Console.WriteLine("Damaged, missing and empty device approval checks passed");

    var removalFile = Path.Combine(folder.FullName, "removal.json");
    var removal = new TrafficEngine(removalFile);
    removal.SetDeviceInternetEnabled("kept", true);
    removal.SetDeviceInternetEnabled("second", true);
    void RejectDeletion()
    {
        var pending = new TrafficEngine(removalFile);
        Check(!pending.EnsureDevice("kept").InternetEnabled, "Revoke access before deleting history");
        throw new IOException("Database unavailable");
    }
    try { removal.RemoveDevice("kept", RejectDeletion); throw new Exception("Delete error swallowed"); }
    catch (IOException) { }
    try { removal.ClearDevices(RejectDeletion); throw new Exception("Clear error swallowed"); }
    catch (IOException) { }
    var reopenedAfterFailure = new TrafficEngine(removalFile);
    Check(reopenedAfterFailure.Devices.Count == 2 && reopenedAfterFailure.Devices.All(d => d.InternetEnabled),
        "A failed database delete must restore the approved list");
    Directory.CreateDirectory(removalFile + ".access.json.tmp");
    bool deletionStarted = false;
    try { removal.ClearDevices(() => deletionStarted = true); }
    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }
    Check(!deletionStarted && removal.Devices.Count == 2, "Approval storage failure must preserve history");

    var file = Path.Combine(folder.FullName, "state.json");
    var usage = new DeviceCalendarUsage();
    var day = new DateTime(2026, 12, 27);
    usage.Advance(day);
    var phone = new TrafficEngine(Path.Combine(folder.FullName, "phone.json"));
    const long mb = 1024 * 1024;
    phone.SetDeviceQuota("phone", 70 * mb, true);
    phone.ProcessSample(Sample("phone", 65 * mb, 5 * mb));
    usage.Add("phone", 70 * mb);
    Check(phone.GetDevice("phone")!.QuotaExceeded, "Session limit");
    phone.SetDeviceQuotaUsedBytes("phone", usage.For("Monthly")["phone"]);
    phone.SetDeviceQuota("phone", 100 * mb, true);
    Check(!phone.GetDevice("phone")!.QuotaExceeded, "30 MB remain after changing cycles");
    phone.ProcessBatch([Sample("phone", 29 * mb, mb)], usage.Monthly);
    usage.Add("phone", 30 * mb);
    phone.ResetDeviceSession("phone", resetQuotaUsage: false);
    Check(phone.GetDevice("phone")!.QuotaExceeded && usage.Monthly["phone"] == 100 * mb,
        "Session reset cannot reopen an exhausted monthly allowance");
    usage.Advance(day.AddDays(1));
    Check(usage.Daily.Count == 0 && usage.Weekly.Count == 0 && usage.Monthly["phone"] == 100 * mb,
        "Monday rollover preserves current month");
    usage.Add("phone", 20);
    usage.Advance(new DateTime(2027, 1, 1));
    Check(usage.Monthly.Count == 0 && usage.Weekly["phone"] == 20, "Month rollover preserves ISO week");

    phone.SetDeviceInternetEnabled("phone", true);
    phone.SetDeviceQuota("daily", 10, true);
    phone.ProcessSample(Sample("daily", 8, 2));
    phone.ResetQuotaUsage(["phone"]);
    Check(phone.GetDevice("phone") is { QuotaExceeded: false, InternetEnabled: true, QuotaUsedBytes: 0 }
        && phone.GetDevice("daily")!.QuotaExceeded, "Renew only monthly allowances");
    Check(phone.GetDevice("phone")!.LifetimeTotalBytes == 100 * mb, "Monthly reset preserves Total");
    phone.ResetLifetimeTotals();
    Check(phone.LifetimeTotalBytes == 0 && phone.GetDevice("daily")!.SessionTotalBytes == 10
        && phone.GetDevice("daily")!.QuotaExceeded, "Total reset preserves sessions and quota usage");
    var reopened = new TrafficEngine(Path.Combine(folder.FullName, "phone.json"));
    Check(reopened.GetDevice("phone") is { LifetimeTotalBytes: 0, QuotaUsedBytes: 0, InternetEnabled: true }
        && reopened.GetDevice("daily") is { LifetimeTotalBytes: 0, QuotaExceeded: true, InternetEnabled: false },
        "Reset state and approvals survive reload");

    var splitEngine = new TrafficEngine(Path.Combine(folder.FullName,"split.json"));
    var splitWindow = new PendingTraffic();
    var edge = new DateTimeOffset(2030,4,1,0,0,0,TimeSpan.Zero);
    splitWindow.Add(edge.AddSeconds(-1),false,1500);
    splitWindow.Add(edge,true,500);
    var slices = new List<TrafficSample>();
    splitWindow.Drain(slices,"a","",2);
    foreach(var slice in slices) splitEngine.ProcessBatch([slice],null,persist:false);
    Check(slices.Count==2 && splitEngine.GetDevice("a") is { DownloadKbps:6, UploadKbps:2, LifetimeTotalBytes:2000 },
        "Hour split preserves full interval speed without double charging");

    var batch = new TrafficEngine(Path.Combine(folder.FullName,"batch.json"));
    batch.SetDeviceQuota("first",100,true);
    var reached = 0;
    batch.DeviceBlockRequested += (_,_) => reached++;
    batch.ProcessBatch([Sample("first",10,1),Sample("FIRST",9,0)],new Dictionary<string,long>{{"first",80}});
    Check(batch.GetDevice("first")!.QuotaUsedBytes==100 && batch.SessionTotalBytes==20 && reached==1,
        "One baseline per MAC across concurrent flows");
    batch.ProcessBatch([Sample("first",15000,0) with { IntervalSeconds=120 }],new Dictionary<string,long>());
    Check(batch.GetDevice("first") is { QuotaUsedBytes:15100, DownloadKbps:1 } && reached==1,
        "Sparse baseline and long sampling interval");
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

using (var meter = new L2HotspotTrafficMonitor())
{
    meter.SetClients([new HotspotClientAddresses("02:00:00:00:00:42",["192.168.1.9","2001:db8::9"])]);
    Check(meter.DrainSamples(120).Single().IntervalSeconds == 120,"Meter preserves elapsed interval");
    Check(meter.DrainSamples(double.NaN).Single().IntervalSeconds == 2,"Invalid interval fallback");
}
{
    int probes=0,starts=0,errors=0;
    RouteRecovery.Run(()=>true,()=>++probes>55,()=>{
        starts++;
        if(starts==1) throw new IOException("adapter pending");
        return Task.FromResult(starts==3);
    },_=>errors++,delay=>Task.CompletedTask).GetAwaiter().GetResult();
    Check(probes==58 && starts==3 && errors==1,"Late adapter and failed restoration retry");
    bool pending=true;
    RouteRecovery.Run(()=>pending,()=>false,()=>throw new Exception("unexpected restart"),_=>errors++,
        delay=>{pending=false;return Task.CompletedTask;}).GetAwaiter().GetResult();
    Check(!pending && errors==1,"Cancel pending restore on manual changes");
    foreach(var scenario in new[]{"normal","wired failure","wifi failure","exit","new share"})
    {
        bool wiredLive=true,wifi=scenario!="new share",closing=false;
        int stops=0;
        var safe=await RouteRecovery.StopForResetAsync(()=>wiredLive,()=>wifi,
            ()=>{
                wiredLive=scenario=="wired failure";
                closing=scenario=="exit";
                if(scenario=="new share")wifi=true;
                return Task.CompletedTask;
            },
            ()=>{stops++;wifi=scenario=="wifi failure";return Task.CompletedTask;},()=>closing);
        Check(safe==(scenario=="normal") && stops==(scenario is "normal" or "wifi failure"?1:0),
            "Reset must preserve intent on failed stop, replacement or exit");
    }
    Console.WriteLine("Routing reset stop failures, interrupted shutdown and new share safeguards passed");
}
{
    var ip=new byte[1500];ip[0]=0x45;ip[9]=6;ip[32]=0x50;
    int cost=NetworkPolicy.RateCharge(ip,1514);
    Check(cost==1460 && NetworkPolicy.RateCharge(ip.AsSpan(0,40),54)==54,"Bulk payload and ACK accounting");
    foreach(int target in new[]{14,20,25})
    {
        var shared=new GroupRate();
        long rate=target*125000L,total=0;
        shared.Configure(rate,0,0);
        for(int ms=0;ms<60000;ms++)
        {
            if(ms%25==0) shared.Observe(false,0,ms,out _);
            if(ms%1000==0) shared.Configure(rate,0,ms);
            for(int flow=0;flow<3 && !shared.DownBlocked;flow++)
                for(int packetIndex=0;packetIndex<3 && !shared.DownBlocked;packetIndex++)
                    if(!shared.Observe(false,cost,ms,out _)) total+=1460;
        }
        Check(Math.Abs(1-total/(60d*rate))<0.01,"Shared throughput target");
        Console.WriteLine($"Synthetic TCP payload: {target} Mbps target, {total/7500000d:F3} Mbps admitted");
    }
}
var simulated = new RateBudget();
simulated.Configure(100000,0);
long admitted = 0;
for (int ms=0; ms<60000; ms++)
{
    if (ms % 25 == 0) simulated.Observe(ms,0);
    for(int flow=0;flow<4;flow++)
        if (!simulated.Observe(ms,1250)) admitted+=1250;
}
Check(Math.Abs(admitted-6000000)<30000,"Four flows share one bandwidth budget");
Console.WriteLine($"Simulated 60 s at 100000 B/s over 4 flows: {admitted} bytes");
var bucket = new RateBudget();
bucket.Configure(100000, 0);
Check(!bucket.Observe(0, 15000) && bucket.Blocked, "Burst budget");
bucket.Configure(100000, 25);
Check(bucket.Observe(25, 1000) && bucket.Blocked, "Refresh must not clear debt");
Check(!bucket.Observe(31,0) && !bucket.Blocked,"Short WAN recovery window");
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
foreach (var other in new[] { "notfacebook.com", "facebook.com.example.org", "graph.facebook.com", "notinstagram.com" })
    Check(NetworkPolicy.Hosts(other).SequenceEqual(new[] { other, "www." + other }), $"Rule scope {other}");
foreach (var (domain, alias, endpoint) in new[]
{
    ("tiktok.com", "www.tiktok.com", "api16-normal-c-alisg.tiktokv.com"),
    ("tiktok.com", "vm.tiktok.com", "v16m.tiktokcdn.com"),
    ("linkedin.com", "m.linkedin.com", "media.licdn.com"),
    ("instagram.com", "www.instagram.com", "i.instagram.com"),
    ("youtube.com", "m.youtube.com", "youtubei.googleapis.com"),
    ("facebook.com", "web.facebook.com", "graph.facebook.com")
})
{
    var hosts = NetworkPolicy.Hosts(domain);
    Check(hosts.SequenceEqual(NetworkPolicy.Hosts(alias)) && hosts.Contains(endpoint), "App aliases " + alias);
    Check(hosts.Distinct().Count() == hosts.Length && hosts.All(host => NetworkPolicy.MatchesAppHost(domain, host)), "App scope " + domain);
    Check(!NetworkPolicy.MatchesAppHost(domain, endpoint + ".example.org") &&
        !NetworkPolicy.MatchesAppHost(domain, "not" + domain), "Reject suffix lookalikes");
}
Check(NetworkPolicy.MatchesSite("www.example.org","example.org") &&
    NetworkPolicy.MatchesSite("youtube.com","r1.googlevideo.com") &&
    !NetworkPolicy.MatchesSite("youtube.com","drive.google.com"), "Full and app scope boundaries");
var cacheTime = DateTime.UtcNow;
var oldIp = IPAddress.Parse("192.0.2.11");
var rotatedIp = IPAddress.Parse("2001:db8::101");
var clockGuard=new ClockChangeDetector(cacheTime,0);
Check(!clockGuard.Observe(cacheTime.AddHours(1),3600000),"Elapsed time alone is not a date change");
Check(clockGuard.Observe(cacheTime.AddMonths(1),3601000),"Detect forward date jump");
Check(clockGuard.Observe(cacheTime,3602000),"Detect restored date");
Check(!clockGuard.Observe(cacheTime.AddSeconds(2),3604000),"Reconcile clock only once");
foreach(var hoursAsleep in new[]{2,36})
{
    var beforePause=new DateTime(2026,12,31,23,55,0,DateTimeKind.Utc);
    var afterPause=beforePause.AddHours(hoursAsleep);
    var gap=new ClockChangeDetector(beforePause,0);
    Check(!gap.Observe(afterPause,hoursAsleep*3600000L),"Suspend gap misclassified as a clock change");
    var staleDns=new WebsiteAddressCache([oldIp],beforePause);
    Check(staleDns.Current(afterPause).Count==0,"Expired DNS survived simulated resume");
    int reconnects=0,readyChecks=0;
    await RouteRecovery.Run(()=>true,()=>++readyChecks>2,()=>Task.FromResult(++reconnects==1),
        ex=>throw ex,_=>Task.CompletedTask);
    Check(reconnects==1 && readyChecks==3,"Multiple starts after simulated reconnect");
}
Console.WriteLine("Simulated 2 h and 36 h gaps, DNS expiry and delayed adapter recovery passed");
var futureCache=new WebsiteAddressCache([oldIp],cacheTime.AddMonths(1));
Check(futureCache.Current(cacheTime).Count==0,"Restoring the date must not pin DNS filters for a month");
var appCache = new WebsiteAddressCache([oldIp], cacheTime);
appCache.Remember([rotatedIp], cacheTime.AddMinutes(1));
Check(appCache.Current(cacheTime.AddMinutes(2)).SetEquals([oldIp, rotatedIp]), "Retain addresses across rotations");
Check(appCache.Current(cacheTime.AddMinutes(10)).SetEquals([rotatedIp]), "Retire stale addresses");
Check(appCache.Observe("tiktok.com", "regional.tiktokv.com", cacheTime) &&
    !appCache.Observe("tiktok.com", "regional.tiktokv.com", cacheTime) &&
    !appCache.Observe("tiktok.com", "unrelated.example", cacheTime), "Limit repeated app lookups");
Console.WriteLine("App domain coverage and DNS rotation checks passed");
static byte[] DnsPacket(bool reply)
{
    byte[] question = [3,97,112,105,7,116,105,107,116,111,107,118,3,99,111,109,0,0,1,0,1];
    byte[] record = [192,12,0,1,0,1,0,0,0,30,0,4,192,0,2,87];
    var packet = new byte[40 + question.Length + (reply ? record.Length : 0)];
    packet[0] = 69;
    packet[9] = 17;
    packet[reply ? 12 : 16] = 8;
    packet[reply ? 13 : 17] = 8;
    packet[reply ? 14 : 18] = 8;
    packet[reply ? 15 : 19] = 8;
    packet[reply ? 16 : 12] = 10;
    packet[reply ? 21 : 23] = 53;
    packet[reply ? 22 : 20] = 123;
    packet[25] = (byte)(packet.Length - 20);
    packet[28] = 88;
    packet[30] = reply ? (byte)129 : (byte)1;
    packet[33] = 1;
    packet[35] = reply ? (byte)1 : (byte)0;
    question.CopyTo(packet, 40);
    if (reply) record.CopyTo(packet, 40 + question.Length);
    return packet;
}
var familyList = new FamilyDomains(["# header", "restricted.example", "com", "bad name.example"]);
Check(familyList.Count == 1 && familyList.Matches("WWW.restricted.EXAMPLE.") &&
    !familyList.Matches("notrestricted.example") && !familyList.Matches("restricted.example.org"),
    "Local family matching requires a complete domain boundary");
var tracker = new AppDnsTracker();
tracker.SetResolvers([]);
var replyPacket = DnsPacket(true);
Check(tracker.Observe(replyPacket, 0, "client", false) == null, "Ignore unsolicited answers");
tracker.Observe(DnsPacket(false), 0, "client", true);
Check(tracker.Observe(replyPacket, 0, "other", false) == null, "Isolate client answers");
var learned = tracker.Observe(replyPacket, 0, "client", false);
Check(learned?.Host == "api.tiktokv.com" && learned.Value.Addresses.Single().ToString() == "192.0.2.87", "Use client DNS answer");
Check(tracker.Observe(replyPacket, 0, "client", false) == null, "No replay");
// Out-of-order CNAME chain, with an unrelated answer in the same packet.
byte[] chain = [..replyPacket[..^16], 3,99,100,110,192,16, 0,1,0,1,0,0,0,30,0,4,192,0,2,90,
    192,12,0,5,0,1,0,0,0,30,0,2,192,33, 3,98,97,100,192,16,0,1,0,1,0,0,0,30,0,4,192,0,2,91];
chain[35]=3;
chain[25]=(byte)(chain.Length-20);
tracker.Observe(DnsPacket(false),0,"client",true);
Check(tracker.Observe(chain,0,"client",false)?.Addresses.Single().ToString()=="192.0.2.90","Follow only the terminal DNS alias");
chain[28+33+20+13]=12;
tracker.Observe(DnsPacket(false),0,"client",true);
Check(tracker.Observe(chain,0,"client",false)==null,"Reject alias cycle");
var ytQuery=DnsPacket(false);
var ytAnswer=DnsPacket(true);
foreach (var packet in new[] {ytQuery,ytAnswer}) "youtube"u8.CopyTo(packet.AsSpan(45,7));
tracker.Observe(ytQuery,0,"client",true);
Check(tracker.Observe(ytAnswer,0,"client",false)?.Host=="api.youtube.com","YouTube DNS correlation");
// A custom full or scheduled rule is not necessarily a built-in app profile.
var customQuery = DnsPacket(false);
var customReply = DnsPacket(true);
foreach (var packet in new[] { customQuery, customReply })
    "example"u8.CopyTo(packet.AsSpan(45,7));
bool MatchCustom(string host) => NetworkPolicy.MatchesSite("example.com",host);
tracker.Observe(customQuery,0,"client",true,scoped:MatchCustom);
Check(tracker.Observe(customReply,0,"client",false,scoped:MatchCustom)?.Host == "api.example.com",
    "Match resolver answers for arbitrary active domains");
Check(!AppDnsTracker.PublicDestination(IPAddress.Parse("192.168.1.160")), "Exclude LAN gateway");
for (int size = 0; size < replyPacket.Length; size++)
    Check(tracker.Observe(replyPacket[..size], 0, "client", false) == null, "Ignore truncated UDP DNS");
Console.WriteLine("Client DNS correlation passed");
var legacyFilterSettings = System.Text.Json.JsonSerializer.Deserialize<EngineSettings>("{}")!;
Check(!legacyFilterSettings.BlockAdultSites && !legacyFilterSettings.ReduceQuicDiscovery && !legacyFilterSettings.LocalDnsEnabled && !legacyFilterSettings.LimitEncryptedDns,
    "No DNS policy or listener on upgrade");
Check(!LocalDnsFilter.Deny("unrelatedtiktok.com", ["tiktok.com"]) &&
    LocalDnsFilter.Deny("api.tiktokv.com", ["tiktok.com"]), "Local DNS profile boundaries");
var queryBytes = DnsPacket(false)[28..];
Check(LocalDnsFilter.Question(queryBytes) == "api.tiktokv.com", "Parse a DNS query");
for (int i = 0; i < queryBytes.Length; i++)
    Check(LocalDnsFilter.Question(queryBytes[..i]) == null, "Ignore incomplete question");
// Windows can reserve a TCP range independently of UDP. Ask TCP for an
// ephemeral loopback port first. Another user of either protocol can still
// win the race before LocalDnsFilter binds both sockets, so retry only binds.
static LocalDnsFilter OpenTestDns(IPEndPoint upstream, IPEndPoint family)
{
    for (int attempt = 1; ; attempt++)
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        try
        {
            return new LocalDnsFilter(IPAddress.Loopback, upstream, IPAddress.IsLoopback,
                ["tiktok.com"], port, familyResolvers: [family]);
        }
        catch (SocketException error) when (attempt < 8 &&
            error.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
        {
            Console.WriteLine($"Loopback DNS bind conflict on attempt {attempt}, requesting a new test port.");
        }
    }
}
using (var dnsDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(6)))
using (var fakeDns = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0)))
using (var familyDns = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Parse("127.0.0.3"), 0)))
using (var local = OpenTestDns((IPEndPoint)fakeDns.Client.LocalEndPoint!, (IPEndPoint)familyDns.Client.LocalEndPoint!))
using (var udpClient = new System.Net.Sockets.UdpClient(System.Net.Sockets.AddressFamily.InterNetwork))
{
    var ct = dnsDeadline.Token;
    var denials = new System.Collections.Concurrent.ConcurrentQueue<(IPAddress Client, string Domain, string Method)>();
    local.Refused += (ip, host, method) => denials.Enqueue((ip, host, method));
    udpClient.Connect(IPAddress.Loopback, local.Port);
    await udpClient.SendAsync(queryBytes.AsMemory(), ct);
    var negative = (await udpClient.ReceiveAsync(ct)).Buffer;
    Check(negative[3] == 131 && negative[0] == queryBytes[0] && negative.Length == queryBytes.Length &&
        fakeDns.Available == 0, "Blocked queries stay local, NXDOMAIN preserves transaction");
    using var tcpClient = new System.Net.Sockets.TcpClient();
    await tcpClient.ConnectAsync(IPAddress.Loopback, local.Port, ct);
    var stream = tcpClient.GetStream();
    byte[] framed = [0, (byte)queryBytes.Length, .. queryBytes];
    await stream.WriteAsync(framed, ct);
    await stream.ReadExactlyAsync(framed, ct);
    Check(framed[2..].SequenceEqual(negative), "TCP and UDP DNS policy agree");
    Check(denials.Count == 2 && denials.All(item => item.Client.Equals(IPAddress.Loopback) &&
        item.Domain == "api.tiktokv.com" && item.Method == "Local DNS refusal"), "Log UDP and TCP refusals with client and hostname");
    local.SetRules([], reduceQuic: true, limitEncrypted: true);
    var httpsQuery = queryBytes.ToArray();
    httpsQuery[^3] = 65;
    await udpClient.SendAsync(httpsQuery.AsMemory(), ct);
    var noHints = (await udpClient.ReceiveAsync(ct)).Buffer;
    Check(noHints[3] == 128 && noHints[7] == 0 && fakeDns.Available == 0, "Suppress HTTPS discovery only");
    byte[] encryptedQuestion = [.. queryBytes[..12], 3, 100, 110, 115, 6, 103, 111, 111, 103, 108, 101, 0, 0, 1, 0, 1];
    await udpClient.SendAsync(encryptedQuestion.AsMemory(), ct);
    Check((await udpClient.ReceiveAsync(ct)).Buffer[3] == 131 && fakeDns.Available == 0, "Known encrypted resolver DNS name");
    Check(denials.Count == 3 && denials.Last().Method == "Secure DNS refusal", "Do not label HTTPS hint suppression as a block");
    local.SetRules([], family: true);
    await udpClient.SendAsync(queryBytes.AsMemory(), ct);
    var familyRequest = await familyDns.ReceiveAsync(ct);
    await familyDns.SendAsync(negative.AsMemory(), familyRequest.RemoteEndPoint, ct);
    Check((await udpClient.ReceiveAsync(ct)).Buffer.SequenceEqual(negative) && fakeDns.Available == 0,
        "Family DNS denial never retried on the ordinary upstream");
    local.SetRules([]);
    await udpClient.SendAsync(queryBytes.AsMemory(), ct);
    var incoming = await fakeDns.ReceiveAsync(ct);
    await fakeDns.SendAsync(replyPacket.AsMemory(28), incoming.RemoteEndPoint, ct);
    Check((await udpClient.ReceiveAsync(ct)).Buffer.SequenceEqual(replyPacket[28..]), "Relay allowed DNS unchanged");
    using var waitingClient = new System.Net.Sockets.TcpClient();
    await waitingClient.ConnectAsync(IPAddress.Loopback, local.Port, ct);
    await udpClient.SendAsync(queryBytes.AsMemory(), ct);
    await fakeDns.ReceiveAsync(ct);
    var port = local.Port;
    var exits = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
    {
        var stopped = local.StopAsync();
        await stopped.WaitAsync(TimeSpan.FromSeconds(3));
        return stopped;
    })).ToArray();
    var shutdowns = await Task.WhenAll(exits);
    Check(shutdowns.All(t => ReferenceEquals(t, shutdowns[0])), "Concurrent DNS shutdown shares one task");
    local.Dispose();
    try
    {
        byte[] eof = new byte[1];
        Check(await waitingClient.GetStream().ReadAsync(eof.AsMemory(), ct) == 0, "DNS closes idle accepted TCP stream");
    }
    catch (IOException ex) when (ex.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionReset })
    {
        // A reset also confirms that the accepted socket is closed.
    }
    using var reboundTcp = new TcpListener(IPAddress.Loopback, port);
    using var reboundUdp = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Loopback, port));
    reboundTcp.Start();
    Console.WriteLine("Concurrent DNS shutdown closed pending TCP and UDP work and released both listeners");
}
for (int cycle = 0; cycle < 24; cycle++)
{
    using var local = OpenTestDns(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 53),
        new IPEndPoint(IPAddress.Parse("127.0.0.3"), 53));
    var port = local.Port;
    await local.StopAsync().WaitAsync(TimeSpan.FromSeconds(3));
    using var udp = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Loopback, port));
    using var tcp = new TcpListener(IPAddress.Loopback, port);
    tcp.Start();
}
Console.WriteLine("24 DNS listener start/stop cycles released both ports");
Console.WriteLine("Loopback DNS and discovery policy checks passed");
var supplemented = NetworkPolicy.SupplementIPv4(["fe80::1"], ["192.168.137.20"]);
Check(supplemented.SequenceEqual(new[] { "192.168.137.20", "fe80::1" }), "Supplement display IP");
Check(NetworkPolicy.SupplementIPv4(["192.168.137.11"], ["192.168.137.20"]).Single() == "192.168.137.11",
    "Never replace a reported IPv4 with a stale neighbor entry");
Check(NetworkPolicy.SupplementIPv4([], ["192.168.137.2", "192.168.137.3"]).Count == 0,
    "Do not guess between two neighbor addresses");
bool priorAccess = true;
Check(NetworkPolicy.AssociationFilters(true, true, ref priorAccess, false, false) == new ClientFilterPolicy(false, true),
    "Keep quota block while connected");
Check(NetworkPolicy.AssociationFilters(true, false, ref priorAccess, true, true) == new ClientFilterPolicy(false, false) && !priorAccess,
    "On Wi-Fi disconnect release stale outbound filters without granting Internet");
Check(NetworkPolicy.AssociationFilters(true, true, ref priorAccess, false, false) == new ClientFilterPolicy(false, false),
    "Allow DHCP response after reassociation while Internet remains denied");
var unknown = NetworkPolicy.ClientFilters(true, false, false, false);
var allowed = NetworkPolicy.ClientFilters(false, false, false, false);
var revoked = NetworkPolicy.ClientFilters(true, true, false, false);
var restoredAccess = NetworkPolicy.ClientFilters(false, true, false, false);
Check(!unknown.PermitInbound && !unknown.BlockOutbound, "New client stays denied but can receive DHCP");
Check(allowed.PermitInbound && !allowed.BlockOutbound, "MAC approval requires no IP lookup");
Check(!revoked.PermitInbound && revoked.BlockOutbound, "Revocation or quota stops both directions");
Check(restoredAccess == allowed, "Re-approval clears the downstream block");
Check(NetworkPolicy.ClientFilters(false, true, true, false) == new ClientFilterPolicy(false, false), "Upload throttle only");
Check(NetworkPolicy.ClientFilters(false, true, false, true) == new ClientFilterPolicy(true, true), "Download throttle only");
Console.WriteLine("Client filter checks passed");

static byte[] MakeHello(string host, bool v6 = false)
{
    // Synthetic TLS ClientHello with one empty extension before SNI.
    byte[] name = System.Text.Encoding.ASCII.GetBytes(host);
    int n = name.Length;
    byte[] body = [3, 3, .. new byte[32], 0, 0, 2, 0x13, 1, 1, 0,
        0, (byte)(13 + n), 0, 23, 0, 0, 0, 0, 0, (byte)(5 + n),
        0, (byte)(3 + n), 0, 0, (byte)n, .. name];
    byte[] record = [22, 3, 1, 0, (byte)(4 + body.Length), 1, 0, 0, (byte)body.Length, .. body];
    int tcp = v6 ? 40 : 20;
    byte[] packet = new byte[tcp + 20 + record.Length];
    packet[0] = v6 ? (byte)0x60 : (byte)0x45;
    packet[v6 ? 5 : 3] = (byte)(packet.Length - (v6 ? 40 : 0));
    packet[v6 ? 6 : 9] = 6;
    IPAddress.Parse(v6 ? "2001:db8::2" : "192.168.1.50").GetAddressBytes().CopyTo(packet, v6 ? 8 : 12);
    IPAddress.Parse(v6 ? "2001:db8::1" : "192.0.2.1").GetAddressBytes().CopyTo(packet, v6 ? 24 : 16);
    packet[tcp+2] = 1;
    packet[tcp+3] = 187;
    packet[tcp+12] = 0x50;
    record.CopyTo(packet, tcp + 20);
    return packet;
}
var helloPacket = MakeHello("api16-normal-c-alisg.TIKTOKV.com");
static byte[] HelloSegment(byte[] packet, int start, int length)
{
    byte[] part = [.. packet[..40], .. packet[(40+start)..(40+start+length)]];
    part[3] = (byte)part.Length;
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(part.AsSpan(24), (uint)start);
    return part;
}
foreach (var (rule, host) in new[]
{
    ("facebook.com", "b-graph.facebook.com"),
    ("www.instagram.com", "i.instagram.com"),
    ("linkedin.com", "media.licdn.com"),
    ("www.tiktok.com", "v16.ttlivecdn.com")
})
{
    var observed = new TikTokHello().Observe(MakeHello(host), "test", 0);
    Check(observed?.Host == host && NetworkPolicy.MatchesAppHost(NetworkPolicy.Profile(rule), observed.Value.Host),
        "Identify app in client TLS with a saved rule: " + rule);
    Check(!NetworkPolicy.MatchesAppHost(rule, host + ".example.org"), "Respect domain boundary");
}
Console.WriteLine("All four app profiles passed TLS checks");
var fragments = new TikTokHello();
for (int split = 1; split < helloPacket.Length - 40; ++split)
{
    var firstPart = HelloSegment(helloPacket, 0, split);
    var lastPart = HelloSegment(helloPacket, split, helloPacket.Length - 40 - split);
    Check(fragments.Observe(firstPart, "one", 1) == null &&
        fragments.Observe(lastPart, "two", 2) == null &&
        fragments.Observe(lastPart, "one", 3)?.Host == "api16-normal-c-alisg.tiktokv.com", "Reassemble for original device only");
}
fragments.Observe(HelloSegment(helloPacket, 0, 55), "one", 0);
fragments.Expire(4000);
Check(fragments.Observe(HelloSegment(helloPacket, 55, helloPacket.Length - 95), "one", 4001) == null, "Expire old fragments");
var tlsMatch = TikTokHello.Match(helloPacket);
Check(tlsMatch?.Client.ToString() == "192.168.1.50" && tlsMatch?.Server.ToString() == "192.0.2.1", "TikTok client/server binding");
Check(TikTokHello.Match(MakeHello("v16.ttlivecdn.com", true))?.Server.ToString() == "2001:db8::1", "IPv6 TikTok");
foreach (var other in new[] { "nottiktok.com", "tiktok.com.example", "unrelated.akamaized.net", "cdn.ibyteimg.com", "example.com" })
    Check(TikTokHello.Match(MakeHello(other)) == null, "Unrelated TLS host " + other);
for (int i = 0; i < helloPacket.Length; ++i)
{
    var cut = helloPacket[..i];
    if (i > 3) cut[3] = (byte)i;
    Check(TikTokHello.Match(cut) == null, "Ignore truncated SNI");
}
helloPacket[9] = 17;
Check(TikTokHello.Match(helloPacket) == null, "Do not infer TikTok from UDP");
helloPacket[9] = 6;
helloPacket[16] = 10;
Check(TikTokHello.Match(helloPacket) == null, "Never learn local server addresses");
helloPacket[16] = 192;
helloPacket[44] = 12;
Check(TikTokHello.Match(helloPacket) == null, "Do not read beyond TLS record");
Console.WriteLine("TikTok TLS checks passed");
if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("CHECK_WFP") == "1")
{
    // Documentation-only destinations on an unused interface. No live client traffic.
    using var wfp = new WfpMacBlockManager(2147483646);
    wfp.Start();
    const string mac = "02:00:00:00:00:99";
    wfp.SetLocalPrefixes(new TrafficScope());
    wfp.SetRateFilters(mac,[IPAddress.Parse("192.0.2.2"),IPAddress.Parse("2001:db8::2")],true,true);
    wfp.SetRateFilters(mac,[],false,false);
    wfp.SetClientFilters(mac, allowed);
    wfp.SetClientFilters("02:00:00:00:00:98", unknown);
    wfp.SetClientFilters(mac, revoked);
    wfp.SetClientFilters(mac, restoredAccess);
    wfp.SetClientFilters(mac, new(true, true));
    wfp.SetClientFilters(mac, new(false, false));
    wfp.SetBlockedWebsiteAddresses([System.Net.IPAddress.Parse("192.0.2.1"), System.Net.IPAddress.Parse("2001:db8::1")]);
    wfp.SetBlockedWebsiteAddresses([oldIp, rotatedIp]);
    wfp.SetBlockedWebsiteAddresses([rotatedIp]);
    wfp.SetBlockedWebsiteAddresses([]);
    var clientIp4 = IPAddress.Parse("192.168.1.50");
    var serverIp4 = IPAddress.Parse("192.0.2.1");
    wfp.SetSiteFlows([new(clientIp4,serverIp4,true),new(clientIp4,serverIp4,false)]);
    wfp.SetSiteFlows([new(clientIp4,serverIp4,false)]);
    wfp.SetSiteFlows([]);
    wfp.BlockApp(mac, clientIp4, serverIp4, "facebook.com", 0);
    wfp.BlockApp(mac, clientIp4, serverIp4, "facebook.com", 2000);
    wfp.BlockApp(mac, IPAddress.Parse("2001:db8::2"), IPAddress.Parse("2001:db8::1"), "facebook.com", 0);
    Check(wfp.AppBlockCount == 2, "Unique client and server pairs");
    wfp.BlockApp(mac, clientIp4, serverIp4, "instagram.com", 2000);
    Check(wfp.AppBlockCount == 3, "Shared IP retains separate rule ownership");
    wfp.PruneApp(2001, (_, _, profile) => profile == "facebook.com");
    Check(wfp.AppBlockCount == 2, "Disabling one profile keeps the other active");
    wfp.PruneApp(120001, (_, _, _) => true);
    Check(wfp.AppBlockCount == 1, "Expiry respects the last match");
    wfp.PruneApp(120002, (_, _, _) => false);
    Check(wfp.AppBlockCount == 0, "Remove inactive client filters");
    Console.WriteLine("Windows filter registration and cleanup passed");
}

var defaultIcsIp = IPAddress.Parse("192.168.137.1");
Check(L2HotspotTrafficMonitor.WifiCaptureScore(NetworkInterfaceType.Ethernet, "LEGION", "Realtek", [defaultIcsIp]) == 0,
    "Ethernet with a retained ICS address never qualifies as the hotspot");
Check(L2HotspotTrafficMonitor.WifiCaptureScore(NetworkInterfaceType.Wireless80211, "Wi-Fi", "Intel Wireless", [defaultIcsIp]) == 0,
    "Physical Wi-Fi upstream is not the virtual hotspot");
Check(L2HotspotTrafficMonitor.WifiCaptureScore(NetworkInterfaceType.Wireless80211, "Virtual", "Microsoft Wi-Fi Direct Virtual Adapter", [gateway]) > 0,
    "Wi-Fi Direct works on a non-default subnet");

var frame = new byte[290];
frame[14] = 0x45;
frame[16] = 1;
frame[17] = 20;
frame[23] = 17;
frame[35] = 68;
frame[37] = 67;
frame[38] = 1;
frame[42] = frame[43] = 1;
frame[44] = 6;
new byte[] { 99, 130, 83, 99, 12, 5, 80, 104, 111, 110, 101, 255 }.CopyTo(frame, 278);
Check(L2HotspotTrafficMonitor.TryReadDhcpName(frame, 14) == "Phone", "DHCP name");
Check(L2HotspotTrafficMonitor.TryReadDhcpName(frame[..289], 14) == null, "Truncated DHCP");
var handshake = (byte[])frame.Clone();
new byte[] { 53, 1, 1, 255 }.CopyTo(handshake, 282);
L2HotspotTrafficMonitor.ReadDhcp(handshake, 14, out var discover);
Check(discover == "Discover", "Observe DHCP before client approval");
handshake[35] = 67;
handshake[37] = 68;
handshake[42] = 2;
handshake[284] = 5;
Check(L2HotspotTrafficMonitor.ReadDhcp(handshake, 14, out var ack) == null && ack == "ACK",
    "DHCP replies report progress without naming the server");
foreach (var malformed in new byte[][] { [12, 9, 0, 0, 0], [53, 1, 5, 255, 0], [0, 0, 0, 0, 12], [0, 0, 0, 0, 0] })
{
    malformed.CopyTo(handshake, 285);
    L2HotspotTrafficMonitor.ReadDhcp(handshake, 14, out var invalidAck);
    Check(invalidAck == null, "Malformed DHCP must not report a successful ACK");
}
foreach (var (kind, expected) in new[]{(2, "Offer"), (5, "ACK"), (6, "NAK")})
{
    handshake[284] = (byte)kind;
    handshake[289] = 255;
    L2HotspotTrafficMonitor.ReadDhcp(handshake, 14, out var observed);
    Check(observed == expected, "DHCP reply with padding");
}
frame[70] = 2;
Check(L2HotspotTrafficMonitor.TryReadDhcpName(frame, 14) == null, "Mismatched sender");

// No running WFP engine. A visible match must still be logged without claiming a block.
using (var monitor = new L2HotspotTrafficMonitor())
{
    var attemptsSeen = new List<SiteVisitDetectedEventArgs>();
    monitor.SiteVisitDetected += (_, item) => attemptsSeen.Add(item);
    var client = IPAddress.Parse("192.168.1.161");
    var destination = IPAddress.Parse("192.0.2.1");
    const string mac = "02:00:00:00:00:01";
    for (int i = 0; i < 2; i++)
        Check(!monitor.ApplyMatchedFilter(mac, client, destination, "test", "one.example", "TLS / SNI"), "No active filter");
    monitor.ApplyMatchedFilter(mac, client, destination, FamilyDomains.Profile, "two.example", "QUIC / nDPI");
    Check(attemptsSeen.Count == 2 && attemptsSeen.All(item => item.Outcome == "Rule match" && item.MacAddress == mac)
        && attemptsSeen[0].Method == "TLS / SNI · Website rule" && attemptsSeen[1].Method == "QUIC / nDPI · Family",
        "Missing or misleading rule match when filtering fails");
}

{
    var macA = "02:00:00:00:00:11";
    var macB = "02:00:00:00:00:22";
    var aIp = IPAddress.Parse("192.168.1.161");
    var bIp = IPAddress.Parse("192.168.1.162");
    var server = IPAddress.Parse("192.0.2.10");
    var other = IPAddress.Parse("192.0.2.11");
    var rule = new SiteRule(Guid.NewGuid(),"example.org",[macA],2,1320,120,0,0);
    var monday = new DateTime(2026,12,28);
    Check(!rule.Active(monday.AddHours(1)) && rule.Active(monday.AddHours(22)) &&
        rule.Active(monday.AddHours(25)) && !rule.Active(monday.AddHours(26)), "Overnight and end-exclusive schedule");
    var work = rule with { Start = 480, End = 960 };
    Check(work.Active(monday.AddHours(8)) && !work.Active(monday.AddHours(16)) && !work.Active(monday.AddHours(33)), "Weekday schedule");
    var groupRule = rule with { Days = 0, Clients = [macA, macB] };
    var allSchedule = work with { Id = Guid.NewGuid(), Clients = [], Domain = "facebook.com" };
    var retiredSpeed = groupRule with { Id = Guid.NewGuid(), Down = 2 };
    var preferences = new EngineSettings { SiteRules = [groupRule, allSchedule, retiredSpeed] };
    Check(!preferences.ActiveSiteRules(monday.AddHours(8)).Any(r => r.Limited), "Legacy site rates must stay inactive");
    preferences.DeviceBlockGroups[macA] = false;
    var active = preferences.ActiveSiteRules(monday.AddHours(8));
    Check(active.Single(r => r.Id == groupRule.Id).Clients.SequenceEqual([macB]), "Pause one device in a shared rule");
    Check(active.Single(r => r.Id == allSchedule.Id).Matches("video.fbcdn.net"), "Scheduled app family remains global");
    preferences.DeviceBlockGroups[macB] = false;
    Check(preferences.ActiveSiteRules(monday.AddHours(16)).Length == 0, "Paused groups must never become all-device rules");
    preferences.DeviceBlockGroups[macA] = true;
    Check(preferences.ActiveSiteRules(monday.AddHours(16)).Single().Clients.SequenceEqual([macA]), "Resume original device rules");
    var during = preferences.GlobalDomains(["always.example"],active);
    var after = preferences.GlobalDomains(["always.example"],preferences.ActiveSiteRules(monday.AddHours(16)));
    Check(during.SetEquals(["always.example","facebook.com"]) && after.SetEquals(["always.example"]),
        "Schedules add to full blocks and never expand a client-only rule");
    Check(preferences.GlobalDomains(["facebook.com"], []).SetEquals(["facebook.com"]),
        "An ended schedule cannot open a full block");
    preferences.WebsiteFiltersEnabled = false;
    Check(preferences.GlobalDomains(["always.example"],active).Count == 0 &&
        preferences.ActiveSiteRules(monday.AddHours(8)).Length == 0,"Master pause");
    var sites = new SitePolicy();
    sites.Clients([(macA,aIp),(macB,bIp)]);
    sites.Configure([rule], new() { [rule.Domain] = [server] });
    Check(sites.DenyAddress(aIp,"www.example.org") && !sites.DenyAddress(bIp,"example.org") &&
        !sites.DenyAddress(aIp,"notexample.org"),"Scoped DNS");
    Check(sites.Snapshot(1).SetEquals([new(aIp,server,true),new(aIp,server,false)]),"Client-only flows");
    sites.Clients([(macA,bIp),(macB,aIp)]);
    Check(sites.Snapshot(2).All(k => k.Client.Equals(bIp)), "IP reassignment");
    sites.Configure([rule with { Days=0, Down=0.01, Clients=[] }],new() { [rule.Domain]=[server,other] });
    Check(sites.Snapshot(10).Count==0,"Site speed does not block idle devices");
    var ipv4 = new byte[20];
    ipv4[0]=0x45;
    server.GetAddressBytes().CopyTo(ipv4,12);
    sites.Charge(macA,ipv4,true,1000,11);
    other.GetAddressBytes().CopyTo(ipv4,12);
    sites.Charge(macA,ipv4,true,1000,11);
    Check(sites.Snapshot(12).SetEquals([new(bIp,server,true),new(bIp,other,true)]),"Shared download budget isolates users and directions");
    Check(sites.Snapshot(3000).Count==0,"Reopen after idle");
    sites.Configure([rule],new());
    Check(sites.Learn(macA,"www.example.org",[server],4000) && sites.Snapshot(4001).Count==2,"Per-client DNS targets");
    sites.Configure([rule with { Domain = "changed.example" }],new());
    Check(sites.Snapshot(4002).Count == 0 && !sites.DenyAddress(bIp,"example.org"),
        "Editing the domain must remove the previous server filters");
    sites.Configure([],new());
    Check(sites.Snapshot(4100).Count==0 && !sites.DenyAddress(bIp,"example.org"),"Pause removes site controls");
    Console.WriteLine("Scheduled rules, device scopes and site rate checks passed");
}

public class FakeCapture : System.Reflection.DispatchProxy
{
    protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args) => null;
}
