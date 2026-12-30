using HotspotManager;
using HotspotManager.Engine;
using HotspotManager.Services;
using System.Reflection;
using System.IO;
using System.Text.Json;

internal static class MeterChecks
{
    internal static void Run(MainWindow window)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object Field(string name) => typeof(MainWindow).GetField(name, flags).GetValue(window);
        var state = Field("_quotaState");
        T Read<T>(string name) => (T)state.GetType().GetProperty(name).GetValue(state);
        var db = (DatabaseService)Field("_database");
        var engine = (TrafficEngine)Field("_trafficEngine");
        var groups = Read<GroupPolicies>("Policies");
        var calendar = Read<DeviceCalendarUsage>("Calendar");
        const string mac = "02:00:00:00:65:01";
        var midnight = new DateTime(2030,4,1,0,0,0,DateTimeKind.Local); // Monday
        var before = midnight.AddSeconds(-1);
        var after = midnight.AddSeconds(1);
        Read<Dictionary<string,string>>("DeviceQuotaPeriods")[mac] = "Monthly";
        engine.SetDeviceQuota(mac,100,true);
        window.ApplyTrafficBatch([],before);
        var id = Guid.NewGuid();
        groups.SaveGroup(id,"Meter fixture",[mac],null,true,100,1,true,before);
        void Reconcile() => typeof(MainWindow).GetMethod("ReconcileGroups",flags).Invoke(window,[groups,after]);
        Reconcile();
        var pending = new PendingTraffic();
        pending.Add(before,false,60);
        pending.Add(after,true,20);
        var samples = new List<TrafficSample>();
        pending.Drain(samples,mac,"192.0.2.1",2);
        window.ApplyTrafficBatch(samples,after);
        if (calendar.Daily[mac]!=20 || calendar.Weekly[mac]!=20 || calendar.Monthly[mac]!=20 ||
            Read<long>("MonthlyUsedBytes")!=20 || groups.For(mac) is not {Used:20, Carried:40} ||
            engine.GetDevice(mac).QuotaUsedBytes!=20)
            throw new Exception("Midnight split, new ISO week or carry");
        window.ResetMonthAt(after);
        if (calendar.Weekly[mac]!=20 || calendar.Daily[mac]!=20 || calendar.Monthly.ContainsKey(mac) ||
            engine.GetDevice(mac).QuotaUsedBytes!=0 || groups.For(mac).Used!=0 || Read<long>("MonthlyUsedBytes")!=0)
            throw new Exception("Monthly reset affected other periods");
        window.ApplyTrafficBatch([new(mac,"",mac,3,4,after)],after);
        if (groups.For(mac).Used!=7 || calendar.Monthly[mac]!=7) throw new Exception("Post-reset membership");
        // A new cycle starting March 15 includes both days, regardless of the April reset.
        db.RecordUsageSample(mac,900,0,midnight.AddMonths(-1).AddDays(14).AddSeconds(-1).ToUniversalTime());
        db.RecordUsageSample(mac,5,0,midnight.AddMonths(-1).AddDays(14).ToUniversalTime());
        groups.SaveGroup(id,"Meter fixture",[mac],null,true,100,15,true,after);
        Reconcile();
        if (groups.For(mac).Used!=92) throw new Exception("Pending non-first cycle");
        using var file = JsonDocument.Parse(File.ReadAllText((string)Field("_quotaStatePath")));
        var saved = file.RootElement.GetProperty("PendingReports").Deserialize<PendingReports>();
        typeof(MainWindow).GetMethod("FlushReportUsageBuffer",flags).Invoke(window,null);
        db.CommitReports(saved);
        if (db.GetDeviceTotalsSince(midnight,midnight.AddDays(1))[mac]!=27 ||
            db.GetDeviceTotalsSince(midnight.AddDays(-1),midnight)[mac]!=60)
            throw new Exception("Replay after reset or wrong UTC bucket");
        groups.Groups.RemoveAll(g=>g.Id==id);
        groups.SaveGroup(id,"Meter fixture",[mac],null,true,100,15,true,after);
        Reconcile();
        if (groups.For(mac).Used!=92) throw new Exception("Committed non-first cycle");
        window.ApplyTrafficBatch([],before);
        if (calendar.Monthly[mac]!=60) throw new Exception("Clock rollback");
        window.ApplyTrafficBatch([],after);
        typeof(MainWindow).GetMethod("ReconcileMonthlyUsage",flags).Invoke(window,[false]);
        if (Read<long>("MonthlyUsedBytes")!=7 || calendar.Monthly[mac]!=7 ||
            engine.GetDevice(mac).QuotaUsedBytes!=7 || calendar.Weekly[mac]!=27)
            throw new Exception("Manual reset undone after clock return");
        window.ApplyTrafficBatch([],DateTime.Now);
        Console.WriteLine("Collector midnight, manual reset, receipt replay and day-15 group passed");
    }
}
