using HotspotManager.Engine;
using System.Text.Json;

internal static class GroupChecks
{
    public static void Run()
    {
        static void Check(bool ok) { if (!ok) throw new Exception("Group policy regression"); }
        var parts = new PendingTraffic();
        var midnight = new DateTimeOffset(2030,4,1,0,0,0,TimeSpan.FromMinutes(330));
        parts.Add(midnight.AddSeconds(-1),true,13);
        parts.Add(midnight,false,40);
        parts.Add(midnight,true,2);
        var split = new List<TrafficSample>();
        Check(parts.Total==55);
        parts.Drain(split,"A","",2);
        Check(parts.Total==0 && split.Count==2 && split[0].BytesSent==13 && split[1].BytesReceived==40 && split[1].BytesSent==2);
        if (OperatingSystem.IsWindows()) Check(!AdapterNeighbors.Read(int.MaxValue,[]).Any());
        var shown = new List<int>();
        Check(QuotaWarnings.Take(799,1000,shown)==0 && QuotaWarnings.Take(800,1000,shown)==80);
        shown=JsonSerializer.Deserialize<List<int>>(JsonSerializer.Serialize(shown))!;
        Check(QuotaWarnings.Take(899,1000,shown)==0 && QuotaWarnings.Take(900,1000,shown)==90);
        shown=JsonSerializer.Deserialize<List<int>>(JsonSerializer.Serialize(shown))!;
        Check(QuotaWarnings.Take(999,1000,shown)==0 && QuotaWarnings.Take(1000,1000,shown)==0);
        shown.Clear();
        Check(QuotaWarnings.Take(1050,1000,shown)==0 && shown.Count==0);
        Check(QuotaWarnings.Take(long.MaxValue-1,long.MaxValue,shown)==90 && shown.SequenceEqual([80,90]));
        Check(QuotaWarnings.Take(90,100,shown)==0 && QuotaWarnings.Take(80,100,shown)==0);
        Console.WriteLine("Quota warning boundaries, jumps and persisted suppression passed");
        var pool=new GroupRate();
        pool.Configure(625000,125000,0);
        // Three clients consume a single 150 ms burst at 5 Mbps.
        for(int i=0;i<3;i++) Check(!pool.Observe(false,31250,0,out _));
        pool.Configure(625000,125000,1);
        Check(pool.DownBlocked && pool.Observe(false,100,1,out _));
        Check(!pool.Observe(true,500,1,out _) && !pool.Observe(false,100,151,out _));
        Check(!L2HotspotTrafficMonitor.SessionExceeded(false,true,500L<<20,2L<<30));
        Check(L2HotspotTrafficMonitor.SessionExceeded(true,true,500L<<20,500L<<20));
        var scope=new TrafficScope([(System.Net.IPAddress.Parse("203.0.113.12"),24)]);
        foreach(var ip in new[]{"192.168.1.4","172.16.5.1","10.10.1.5","203.0.113.2","fe80::2","fd01::a","ff02::1","8.8.8.8","2606:4700:4700::1111"})
        foreach(var upload in new[]{false,true})
        {
            var bytes=System.Net.IPAddress.Parse(ip).GetAddressBytes();
            var packet=new byte[40];
            packet[0]=(byte)(bytes.Length==4?0x45:0x60);
            bytes.CopyTo(packet,bytes.Length==4?(upload?16:12):(upload?24:8));
            Check(scope.IsLan(packet,upload)==(ip!="8.8.8.8" && !ip.StartsWith("2606:")));
        }
        var calendar=new DeviceCalendarUsage();
        var dec=new DateTime(2026,12,29);
        Check(calendar.SwitchTotal("2026-12","2027-01",700)==0);
        calendar.Advance(dec); calendar.Add("A",700);
        calendar.Advance(dec.AddMonths(1)); calendar.Add("A",40);
        calendar=JsonSerializer.Deserialize<DeviceCalendarUsage>(JsonSerializer.Serialize(calendar))!;
        Check(calendar.SwitchTotal("2027-01","2026-12",40)==700);
        Check(calendar.SwitchTotal("2026-12","2027-01",701)==40);
        calendar.Advance(dec);
        Check(calendar.Monthly["A"]==700 && calendar.Daily["A"]==700 && calendar.Weekly["A"]==700);
        calendar.Advance(dec.AddMonths(1));
        Check(calendar.Monthly["A"]==40);
        var policies = new GroupPolicies();
        var family=Guid.NewGuid();
        var other=Guid.NewGuid();
        var profile=Guid.NewGuid();
        var now=new DateTime(2028,1,31);
        var device=new DeviceTrafficSnapshot { DeviceKey="a", InternetEnabled=true, DownloadLimitMbps=2 };
        Check(policies.Resolve(device) == new EffectiveAccess(true,2,0,"allowed"));
        policies.SaveProfile(new(profile,"Basic",5,1));
        policies.SaveGroup(family,"Family",["A","b"],profile,true,200,31,true,now);
        Check(policies.Resolve(device)==new EffectiveAccess(true,2,1,"allowed"));
        TrafficSample Sample(string mac,long bytes) => new(mac,"",mac,bytes,0,DateTimeOffset.UtcNow);
        policies.Accrue(now,[Sample("a",100),Sample("b",50),Sample("A",50)]);
        Check(policies.Resolve(device)==new EffectiveAccess(true,1,0.5,"shared") && device.InternetEnabled);
        policies=JsonSerializer.Deserialize<GroupPolicies>(JsonSerializer.Serialize(policies))!;
        Check(policies.For("a")!.Spent);
        policies.SaveGroup(other,"Guests",["a"],null,false,0,1,false,now);
        Check(policies.For("a")!.Id==other && policies.For("b")!.Used==200);
        device.InternetEnabled=false;
        Check(!policies.Resolve(device).Allowed);
        device.InternetEnabled=true;
        device.QuotaEnabled=true;
        device.QuotaBytes=device.QuotaUsedBytes=10;
        Check(!policies.Resolve(device).Allowed);
        policies.SaveGroup(family,"Home",["b"],null,true,300,31,true,now);
        Check(policies.For("b")!.Renewal(now)==new DateTime(2028,2,29));
        policies.Accrue(now.AddMonths(1),[Sample("b",10)]);
        Check(policies.For("b") is { Used:10, Carried:100, AvailableBytes:400 });
        var restored = JsonSerializer.Deserialize<GroupPolicies>(JsonSerializer.Serialize(policies))!;
        restored.Accrue(new DateTime(2028,3,30),[Sample("b",15)]);
        Check(restored.For("b") is { Used:25, Carried:100 });
        restored.Accrue(new DateTime(2028,3,31),[Sample("b",5)]);
        Check(restored.For("b") is { Used:5, Carried:275 });
        restored.Accrue(now,[]);
        Check(restored.For("b")!.Used==200);
        restored=JsonSerializer.Deserialize<GroupPolicies>(JsonSerializer.Serialize(restored))!;
        restored.Accrue(new DateTime(2028,3,31),[]);
        Check(restored.For("b") is { Used:5, Carried:275 });
        policies.Accrue(now.AddMonths(4),[]);
        Check(policies.For("b") is { Used:0, Carried:0 });
        policies.Accrue(now.AddMonths(4),[Sample("b",long.MaxValue),Sample("b",42)]);
        Check(policies.For("b")!.Used==long.MaxValue);
        policies.Validate(m=>m is "a" or "b",now.AddMonths(4));
        policies.Groups[0]=policies.Groups[0] with { Members=["a","A"] };
        try { policies.Validate(_=>true,now.AddMonths(4));throw new Exception("Accepted duplicate membership"); }
        catch (InvalidDataException) { }
        var legacy=JsonSerializer.Deserialize<DeviceGroup>("{}")!;
        Check(legacy.AfterDown==1 && legacy.AfterUp==0.5 && !legacy.ShareSpeed);
        var test=new GroupPolicies();
        var totals=new Dictionary<string,long>{{"A",2680},{"B",1860}};
        test.SaveGroup(family,"Home",["A","B"],null,true,4000,1,false,dec,true,0.8,0.2);
        test.Reconcile(_=>totals);
        Check(test.For("A") is { Used:4540,Spent:true });
        test.Accrue(dec.AddMonths(1),[Sample("A",40)]);
        test=JsonSerializer.Deserialize<GroupPolicies>(JsonSerializer.Serialize(test))!;
        test.Accrue(dec,[]);
        test.Reconcile(_=>totals);
        Check(test.For("A")!.Used==4540);
        test.SaveGroup(other,"Other",["A"],null,false,0,1,false,dec);
        test.Reconcile(_=>totals);
        Check(test.For("A")!.Used==2680 && test.For("B")!.Used==1860);
        Console.WriteLine("Group allowance, moves, persistence, precedence and renewal passed");
    }
}
