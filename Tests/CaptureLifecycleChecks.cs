using HotspotManager.Engine;

internal static class CaptureLifecycleChecks
{
    internal static async Task Run()
    {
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
}
