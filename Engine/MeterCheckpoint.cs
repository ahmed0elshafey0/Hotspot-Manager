namespace HotspotManager.Engine;

// Single writer under the application lease. The directory rename publishes
// both snapshots together. A missing source during recovery was already moved.
internal static class MeterCheckpoint
{
    internal const string Traffic = "engine-traffic-state.json";
    internal const string Quota = "quota-state.json";

    internal static void Save(string root, Action<string> writeTraffic, Action<string> writeQuota)
    {
        Recover(root);
        var next = Directory.CreateDirectory(Path.Combine(root, "meter.next")).FullName;
        writeTraffic(Path.Combine(next, Traffic));
        writeQuota(Path.Combine(next, Quota));
        Directory.Move(next, Path.Combine(root, "meter.pending"));
        Recover(root);
    }

    internal static void Recover(string root)
    {
        var pending = Path.Combine(root, "meter.pending");
        if (!Directory.Exists(pending)) return;
        foreach (var name in new[] { Traffic, Quota })
        {
            var source = Path.Combine(pending, name);
            if (File.Exists(source)) File.Move(source, Path.Combine(root, name), true);
        }
        Directory.Delete(pending);
    }

    internal static void Write(string path, string json)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        stream.Write(System.Text.Encoding.UTF8.GetBytes(json));
        stream.Flush(true);
    }
}
