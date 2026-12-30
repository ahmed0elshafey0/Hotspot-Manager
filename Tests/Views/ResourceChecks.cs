using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Threading;
using HotspotManager.Services;

internal static class ResourceChecks
{
    [DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr process, uint flags);

    private static bool _ran;

    // Run once per manual Windows validation. Main and release workflows retain the fast checks.
    // Use only the existing synthetic storage fixture and dispatcher. Never start a network listener.
    internal static void Sample(Func<WebCommand,JsonElement> request, string expectedDevice)
    {
        if (_ran || Environment.GetEnvironmentVariable("GITHUB_EVENT_NAME")!="workflow_dispatch") return;
        _ran=true;
        using var process=Process.GetCurrentProcess();
        var timer=Stopwatch.StartNew();
        var reads=0;
        void Read()
        {
            var snapshot=request(new("state",DevicesOnly:++reads%20!=0));
            if (!snapshot.GetProperty("clients").EnumerateArray().Any(c=>c.GetProperty("mac").GetString()==expectedDevice))
                throw new InvalidOperationException("Lost the fixture device during repeated refreshes.");
        }
        void Measure()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var heap=GC.GetTotalMemory(true);
            process.Refresh();
            Console.WriteLine($"Resource sample ms={timer.ElapsedMilliseconds} reads={reads} handles={process.HandleCount} " +
                $"gdi={GetGuiResources(process.Handle,0)} user={GetGuiResources(process.Handle,1)} " +
                $"heap={heap} private={process.PrivateMemorySize64} working={process.WorkingSet64} cpuMs={process.TotalProcessorTime.TotalMilliseconds:F0}");
        }
        for (int i=0;i<40;i++) Read();
        Measure();
        for(int pass=0;pass<4;pass++)
        {
            var start=timer.ElapsedMilliseconds;
            do
            {
                Read();
                // Simulate a fast polling client while still processing normal window events.
                var frame=new DispatcherFrame();
                var pause=new DispatcherTimer(DispatcherPriority.Background) { Interval=TimeSpan.FromMilliseconds(75) };
                void Resume(object sender, EventArgs args) => frame.Continue=false;
                pause.Tick+=Resume;
                pause.Start();
                try { Dispatcher.PushFrame(frame); }
                finally { pause.Stop(); pause.Tick-=Resume; }
            } while(timer.ElapsedMilliseconds-start<30000);
            Measure();
        }
        Console.WriteLine("Two-minute WPF and SQLite refresh sampling complete");
    }
}
