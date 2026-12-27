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
    Check(restored.LifetimeTotalBytes == 60 && restored.GetDevice("a")?.QuotaUsedBytes == 100, "Reload");
    engine.ProcessSample(Sample("a", long.MaxValue, 1));
    Check(engine.LifetimeTotalBytes == long.MaxValue && devices == 1 && totals == 1, "Overflow / duplicate events");
    Console.WriteLine("Traffic checks passed");
}
finally { folder.Delete(true); }
