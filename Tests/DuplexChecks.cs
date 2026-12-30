using HotspotManager.Engine;
using static HotspotManager.Engine.L2HotspotTrafficMonitor;

internal static class DuplexChecks
{
    internal static void Run()
    {
        static void Require(bool result, string name)
        {
            if (!result) throw new Exception("WAN duplex: " + name);
        }

        // Contending capture callbacks may consume just one initial burst per direction.
        var shared = new GroupRate();
        shared.Configure(625000,125000,0);
        int received=0, sent=0;
        Parallel.For(0,6000,i =>
        {
            var upload = i%2 == 0;
            if (shared.Observe(upload,1250,0,out _)) return;
            if (upload) Interlocked.Add(ref sent,1250);
            else Interlocked.Add(ref received,1250);
        });
        Require(received==93750 && sent==18750,"concurrent debt");
        shared.Configure(625000,125000,1);
        Require(shared.DownBlocked && shared.UpBlocked,"refresh refilled a bucket");
        Require(!shared.Observe(false,1250,3000,out _) && !shared.Observe(true,1250,3000,out _),"idle recovery");

        var profile = new BandwidthProfile(Guid.NewGuid(),"Test",5,2);
        var policies = new GroupPolicies();
        policies.SaveProfile(profile);
        var group = new DeviceGroup(Guid.NewGuid(),"Test",["a","b","c"],profile.Id,true,100,1,
            ShareSpeed:true,AfterDown:1,AfterUp:0.5);
        policies.Groups.Add(group);
        Require((group with { Used=100 }).Limits(profile with { Down=0, Up=0.2 })==(1,0.2),"fallback raised profile");
        foreach (var pooled in new[]{true,false})
        foreach (var used in new[]{0,100})
        {
            policies.Groups[0] = group with { ShareSpeed=pooled, Used=used };
            var (down,up) = policies.Groups[0].Limits(profile);
            var clients = group.Members.Select(mac => new DeviceTrafficSnapshot
            {
                DeviceKey=mac, InternetEnabled=true, DownloadLimitMbps=mac=="a"?0.4:0, UploadLimitMbps=mac=="a"?0.1:0
            }).ToArray();
            var individual = clients.Select(_ => new[]{new RateBudget(),new RateBudget()}).ToArray();
            var pool = new GroupRate();
            var totals = new long[3,2];
            for (int ms=0;ms<60000;ms++)
            {
                if (ms%1000==0)
                {
                    if(pooled) pool.Configure(RateToBytesPerSecond(down),RateToBytesPerSecond(up),ms);
                    for (int i=0;i<clients.Length;i++)
                    {
                        var client=clients[i];
                        var effective=policies.Resolve(client);
                        Require(effective.Allowed,"group disconnect");
                        individual[i][0].Configure(RateToBytesPerSecond(pooled?client.DownloadLimitMbps:effective.Down),ms);
                        individual[i][1].Configure(RateToBytesPerSecond(pooled?client.UploadLimitMbps:effective.Up),ms);
                    }
                }
                for (int dir=0;dir<2;dir++)
                {
                    var upload=dir==1;
                    if(ms%25==0)
                    {
                        pool.Observe(upload,0,ms,out _);
                        foreach(var budgets in individual) budgets[dir].Observe(ms,0);
                    }
                    for(int j=0;j<3;j++)
                    {
                        var i=(ms+j)%3;
                        if(pooled && (upload?pool.UpBlocked:pool.DownBlocked)) break;
                        if(individual[i][dir].Observe(ms,1250)) continue;
                        if(!pooled || !pool.Observe(upload,1250,ms,out _)) totals[i,dir]+=1250;
                    }
                }
            }
            double Mbps(int i,int dir) => totals[i,dir]/7500000d;
            double Sum(int dir) => Mbps(0,dir)+Mbps(1,dir)+Mbps(2,dir);
            bool Near(double actual,double target) => Math.Abs(actual/target-1)<0.01;
            Require(Near(Sum(0),pooled?down:down*2+0.4) && Near(Sum(1),pooled?up:up*2+0.1),"aggregate throughput");
            Require(Mbps(0,0)<=0.404 && Mbps(0,1)<=0.101,"individual limit");
            for(int i=0;i<3;i++) Require(Mbps(i,0)>0 && Mbps(i,1)>0,"starvation");
            Console.WriteLine($"WAN simulation pooled={pooled} used={used} down={Sum(0):F3} up={Sum(1):F3} Mbps");
        }
    }
}
