using HotspotManager.Engine;
using System.Text.Json;

internal static class GroupChecks
{
    public static void Run()
    {
        static void Check(bool ok) { if (!ok) throw new Exception("Group policy regression"); }
        var pool=new SharedAllowance(10000,5000);
        int crossings=0;
        Parallel.For(0,8,i=>{
            for(int j=0;j<2000;j++)
                if (pool.TryCharge(1,out var crossed) && crossed) Interlocked.Increment(ref crossings);
        });
        Check(pool.Used==10000 && crossings==1 && pool.Spent);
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
        Check(policies.Resolve(device).Reason=="shared" && device.InternetEnabled);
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
        policies.Accrue(now.AddMonths(4),[]);
        Check(policies.For("b") is { Used:0, Carried:0 });
        policies.Accrue(now.AddMonths(4),[Sample("b",long.MaxValue),Sample("b",42)]);
        Check(policies.For("b")!.Used==long.MaxValue);
        policies.Validate(m=>m is "a" or "b",now.AddMonths(4));
        policies.Groups[0]=policies.Groups[0] with { Members=["a","A"] };
        try { policies.Validate(_=>true,now.AddMonths(4));throw new Exception("Accepted duplicate membership"); }
        catch (InvalidDataException) { }
        Console.WriteLine("Group allowance, moves, persistence, precedence and renewal passed");
    }
}
