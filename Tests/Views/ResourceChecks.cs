using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Threading;
using HotspotManager.Services;

internal static class ResourceChecks
{
    [DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr process, uint flags);

    private static bool _ran;

    // Run against the existing WPF dispatcher and synthetic SQLite store.
    internal static void Sample(Func<WebCommand, JsonElement> request, string expectedDevice)
    {
        if (_ran || Environment.GetEnvironmentVariable("GITHUB_EVENT_NAME") != "workflow_dispatch") return;
        _ran = true;
        var path = Environment.GetEnvironmentVariable("ROUTEPILOT_SOAK_CSV");
        bool extended = !string.IsNullOrEmpty(path);
        using var csv = extended ? new StreamWriter(path) { AutoFlush = true } : null;
        csv?.WriteLine("elapsed_ms,phase,reads,cycles,frames,handles,gdi,user,threads,heap_bytes,private_bytes,working_bytes,cpu_ms");
        using var process = Process.GetCurrentProcess();
        var timer = new Stopwatch();
        int reads = 0, cycles = 0, frames = 0;

        void Read()
        {
            var snapshot = request(new("state", DevicesOnly: ++reads % 20 != 0));
            if (!snapshot.GetProperty("clients").EnumerateArray().Any(c => c.GetProperty("mac").GetString() == expectedDevice))
                throw new InvalidOperationException("Lost the fixture device during repeated refreshes.");
        }

        void Measure(bool collect)
        {
            if (collect)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            var heap = GC.GetTotalMemory(collect);
            process.Refresh();
            var elapsed = timer.ElapsedMilliseconds;
            var handles = process.HandleCount;
            var gdi = GetGuiResources(process.Handle, 0);
            var user = GetGuiResources(process.Handle, 1);
            var threads = process.Threads.Count;
            var privateBytes = process.PrivateMemorySize64;
            var working = process.WorkingSet64;
            var cpu = (long)process.TotalProcessorTime.TotalMilliseconds;
            var phase = collect ? "collected" : "natural";
            csv?.WriteLine($"{elapsed},{phase},{reads},{cycles},{frames},{handles},{gdi},{user},{threads},{heap},{privateBytes},{working},{cpu}");
            Console.WriteLine($"Resource sample ms={elapsed} reads={reads} handles={handles} gdi={gdi} user={user} " +
                $"heap={heap} private={privateBytes} working={working} cpuMs={cpu} threads={threads} cycles={cycles} phase={phase}");
        }

        void Cycle()
        {
            using var meter = CaptureFixture.Meter();
            var device = CaptureFixture.CreateDevice();
            device.Start(meter).GetAwaiter().GetResult();
            for (int i = 0; i < 10; i++)
            {
                for (int packet = 0; packet < 100; packet++) device.Emit();
                Read();
                Pump();
            }
            meter.Stop();
            device.VerifyClosed();
            if (meter.IsRunning || meter.PacketsSeen != 1000 || meter.UploadBytes != 128000 || meter.FailureMessage != null)
                throw new InvalidOperationException($"Capture cycle {cycles + 1} failed. {meter.Status}");
            cycles++;
            frames += 1000;
        }

        for (int i = 0; i < 40; i++) Read();
        Cycle();
        timer.Start();
        Measure(true);
        int samples = extended ? 120 : 4;
        for (int sample = 1; sample <= samples; sample++)
        {
            long deadline = sample * (extended ? 60000L : 30000L);
            while (timer.ElapsedMilliseconds < deadline)
            {
                if (extended) Cycle();
                else { Read(); Pump(); }
            }
            if (extended) Measure(false);
            if (!extended || sample % 15 == 0) Measure(true);
        }
        Console.WriteLine($"Resource sampling complete after {timer.Elapsed}, {cycles} capture cycles, {frames} frames");
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        var pause = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(75) };
        void Resume(object sender, EventArgs args) => frame.Continue = false;
        pause.Tick += Resume;
        pause.Start();
        try { Dispatcher.PushFrame(frame); }
        finally { pause.Stop(); pause.Tick -= Resume; }
    }
}
