using HotspotManager.Engine;

internal static class CaptureLifecycleChecks
{
    internal static async Task Run()
    {
        await StopDuringPacket();
        await ConcurrentPolicies();
        using var meter = CaptureFixture.Meter();
        foreach (var failure in new[] { "Open", "StartCapture", "StopCapture" })
        {
            var broken = CaptureFixture.CreateDevice();
            broken.FailAt = failure;
            try
            {
                await broken.Start(meter);
                if (failure != "StopCapture") throw new Exception("Expected " + failure + " to fail");
            }
            catch (IOException ex) when (ex.Message == "Simulated " + failure) { }
            meter.Stop();
            broken.VerifyClosed();
            if (meter.IsRunning) throw new Exception("Failed capture remained active");
        }

        var delay = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int attempts = 0;
        var retry = meter.OpenWithRetryAsync(() =>
        {
            attempts++;
            throw new L2HotspotTrafficMonitor.AdapterPendingException("fixture");
        }, _ => delay.Task);
        meter.Stop();
        delay.SetResult();
        try { await retry; throw new Exception("Retry survived stop"); }
        catch (OperationCanceledException) { }
        if (attempts != 1) throw new Exception("Retried retired device");

        Action? retired = null;
        for (int cycle = 0; cycle < 200; cycle++)
        {
            var source = CaptureFixture.CreateDevice();
            await source.Start(meter);
            retired?.Invoke();
            source.Emit();
            if (!meter.IsRunning || meter.PacketsSeen != cycle + 1 || meter.UploadBytes != (cycle + 1) * 128)
                throw new Exception($"Stale event or incorrect capture totals: {meter.PacketsSeen}, {meter.UploadBytes}, {meter.Status}");
            retired = source.LateCallbacks();
            await Task.WhenAll(Task.Run(meter.Stop), Task.Run(meter.Stop)).WaitAsync(TimeSpan.FromSeconds(5));
            source.VerifyClosed();
        }
        Console.WriteLine("200 repeated capture cycles, concurrent stop, failed startup, queued retry and late callbacks passed");
    }

    private static async Task ConcurrentPolicies()
    {
        using var meter=CaptureFixture.Meter();
        var source=CaptureFixture.CreateDevice();
        string[] keys=["02:00:00:00:00:2A","02:00:00:00:00:2B","02:00:00:00:00:2C"];
        meter.SetClients(keys.Select((key,i)=>new HotspotClientAddresses(key,[$"192.168.1.{9+i}"])));
        meter.SetDevicePolicy(keys[0],true,128*25,true);
        meter.SetDevicePolicy(keys[1],true,128*75,true);
        meter.SetDevicePolicy(keys[2],false,0,false);
        var reached=new List<string>();
        meter.DeviceQuotaReached+=(_,e)=>reached.Add(e.MacAddress);
        await source.Start(meter);
        Parallel.For(0,300,i=>{
            byte suffix=(byte)(42+i%3);
            source.EmitClient(suffix,true);
            source.EmitClient(suffix,false);
        });
        meter.Stop();
        source.VerifyClosed();
        var samples=meter.DrainSamples(2);
        long Sent(string key)=>samples.Where(s=>s.MacAddress==key).Sum(s=>s.BytesSent);
        if(meter.LanBytes!=300*128 || meter.UploadBytes!=100*128 ||
           Sent(keys[0])!=25*128 || Sent(keys[1])!=75*128 || Sent(keys[2])!=0 ||
           !reached.Order().SequenceEqual(keys.Take(2)))throw new Exception("Concurrent LAN or quota isolation");
        Console.WriteLine("Three simultaneous clients, two quota cutoffs, one denied and 300 excluded LAN frames passed");
    }

    private static async Task StopDuringPacket()
    {
        using var meter = CaptureFixture.Meter();
        var source = CaptureFixture.CreateDevice();
        await source.Start(meter);
        try
        {
            meter.PrepareEthernet("fixture");
            throw new Exception("Allowed duplicate adapter preparation");
        }
        catch (InvalidOperationException) when (meter.IsWifi && meter.IsRunning) { }

        using var inside = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        meter.SetDevicePolicy("02:00:00:00:00:2A", true, 128, true);
        meter.DeviceQuotaReached += (_, _) =>
        {
            inside.Set();
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Fixture callback stalled");
        };
        var packet = Task.Run(source.Emit);
        if (!inside.Wait(TimeSpan.FromSeconds(5))) throw new Exception("Packet never reached the quota callback");
        var stop = Task.Run(meter.Stop);
        try
        {
            if (!SpinWait.SpinUntil(() => !meter.IsRunning, TimeSpan.FromSeconds(5)) || stop.IsCompleted)
                throw new Exception("Shutdown did not drain the active callback");
        }
        finally { release.Set(); }
        await Task.WhenAll(packet, stop).WaitAsync(TimeSpan.FromSeconds(5));
        source.VerifyClosed();
        if (meter.DrainSamples(1).Sum(s => s.BytesSent) != 128 || meter.DrainSamples(1).Sum(s => s.BytesSent) != 0)
            throw new Exception("Final packet lost or counted twice");
        Console.WriteLine("In-flight capture drained before close, final upload charged exactly once");
    }
}
