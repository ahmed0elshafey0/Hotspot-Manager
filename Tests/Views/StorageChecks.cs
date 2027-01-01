using HotspotManager.Services;
using Microsoft.Data.Sqlite;
using System.IO;

internal static class StorageChecks
{
    internal static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("RoutePilot-storage-");
        var path = Path.Combine(folder.FullName, "legacy.db");
        try
        {
            var usagePath = Path.Combine(folder.FullName, "meter.db");
            var meter = new DatabaseService(usagePath);
            meter.Initialize();
            var hour = new DateTime(2028, 2, 29, 23, 0, 0, DateTimeKind.Utc);
            meter.StartDeviceSession("PHONE", "192.168.1.2");
            var previousId = meter.ActiveSessionIds()["PHONE"];
            meter.EndDeviceSession("PHONE", "Reconnected");
            meter.StartDeviceSession("PHONE", "192.168.1.3");
            var currentId = meter.ActiveSessionIds()["PHONE"];
            var pending = new PendingReports(Guid.NewGuid(), hour.AddMinutes(58),
                [new("PHONE", hour, 30, 20), new("PC", hour, 10, 5)], [new(previousId, "PHONE", 30, 20)]);
            meter.CommitReports(pending);
            var reopenedMeter = new DatabaseService(usagePath);
            reopenedMeter.Initialize();
            reopenedMeter.CommitReports(System.Text.Json.JsonSerializer.Deserialize<PendingReports>(
                System.Text.Json.JsonSerializer.Serialize(pending))!);
            var first = reopenedMeter.GetDeviceTotalsSince(hour);
            if (first["PHONE"] != 50 || first["PC"] != 15) throw new Exception("Duplicate report replay");
            var next = pending with { Id = Guid.NewGuid(), Sessions = [new(currentId, "PHONE", 30, 20)] };
            using (var probe = new SqliteConnection($"Data Source={usagePath};Pooling=False"))
            {
                probe.Open();
                using var fault = probe.CreateCommand();
                fault.CommandText = "CREATE TRIGGER reject_second BEFORE INSERT ON UsageRecords WHEN NEW.DeviceId='PC' BEGIN SELECT RAISE(ABORT,'interrupted'); END;";
                fault.ExecuteNonQuery();
                try { reopenedMeter.CommitReports(next); throw new Exception("Missing simulated failure"); }
                catch (SqliteException ex) when (ex.SqliteErrorCode == 19) { }
                if (reopenedMeter.GetDeviceTotalsSince(hour)["PHONE"] != 50) throw new Exception("Partial report committed");
                fault.CommandText = "DROP TRIGGER reject_second";
                fault.ExecuteNonQuery();
            }
            reopenedMeter.CommitReports(next);
            reopenedMeter.CommitReports(next);
            if (reopenedMeter.GetDeviceTotalsSince(hour)["PHONE"] != 100) throw new Exception("New receipt ignored");
            var sessions = reopenedMeter.GetSessionReports();
            if (sessions.Count != 2 || sessions.Any(row => row.Total != "50 B"))
                throw new Exception("Session replay or reconnect charged the wrong connection");
            Console.WriteLine("Session reconnect and rollback passed");
            Console.WriteLine("SQLite usage receipt and restart replay passed");

            var book = Path.Combine(folder.FullName,"report.xlsx");
            ReportWorkbook.Write(book,[["Device","MAC"],["=literal","جهاز & < >"],["9007199254740993","  أحمد\r\nجهاز  "],["note\u000B","📡 _x000B_"]],true);
            using (var zip = System.IO.Compression.ZipFile.OpenRead(book))
            {
                using var stream=zip.GetEntry("xl/worksheets/report.xml").Open();
                var xml=System.Xml.Linq.XDocument.Load(stream);
                if (!xml.Root.Value.Contains("=literalجهاز & < >9007199254740993  أحمد\r\nجهاز  note_x000B_📡 _x005F_x000B_") || xml.Descendants().Any(e=>e.Name.LocalName=="f"))
                    throw new Exception("Workbook escaping");
            }
            using (var cancelWorkbook = new CancellationTokenSource())
            using (var partialWorkbook = new MemoryStream())
            {
                var cancelled = false;
                try { ReportWorkbook.Write(partialWorkbook, new CancelledReportRows(cancelWorkbook), true, cancelWorkbook.Token); }
                catch (OperationCanceledException ex) when (ex.CancellationToken == cancelWorkbook.Token) { cancelled = true; }
                if (!cancelled) throw new Exception("Workbook writer ignored cancellation between rows");
            }
            using (var old = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                old.Open();
                using var command = old.CreateCommand();
                command.CommandText = """
                    CREATE TABLE Devices(DeviceId TEXT PRIMARY KEY,DisplayName TEXT,MacAddress TEXT NOT NULL UNIQUE,
                      FirstSeenUtc TEXT NOT NULL,LastSeenUtc TEXT);
                    INSERT INTO Devices VALUES('02:00:00:00:00:AA','Legacy','02:00:00:00:00:AA','2025-01-01T00:00:00.0000000Z',NULL);
                    """;
                command.ExecuteNonQuery();
            }
            const string mac = "02:00:00:00:00:AA";
            var db = new DatabaseService(path);
            db.Initialize();
            db.Initialize();
            if (folder.GetFiles("*.bak").Length!=1 || db.GetDevices().Single().UserAlias!="Legacy")
                throw new Exception("Migration failed to preserve data or snapshot exactly once");
            CheckImportJournal(db, path);
            db.RecordEvent(mac, "INTERNET_ALLOWED", "approved");
            db.RecordEvent(mac, "CONNECTED", "activity");
            if (!db.LastAllowedDevices().Contains(mac)) throw new Exception("Missing access history");
            db.RecordEvent(mac.ToLowerInvariant(), "INTERNET_BLOCKED", "disabled");
            if (db.LastAllowedDevices().Contains(mac)) throw new Exception("Stale approval after block");
            var queueResults = new List<int>();
            var queue = new DispatcherBuffer<int>(System.Windows.Threading.Dispatcher.CurrentDispatcher, 65,
                batch => { if (batch.Count > 32) throw new Exception("Oversize batch"); queueResults.AddRange(batch); },
                error => throw error);
            for (int i = 0; i < 10000; i++) queue.Post(i);
            queue.Close(true);
            queue.Post(-1);
            queue.Close(true);
            if (!queueResults.SequenceEqual(Enumerable.Range(0,65)) || queue.Skipped != 9935)
                throw new Exception("Queue overflow or shutdown");
            db.RecordEvent(mac,"QUOTA_CHANGED","Quota set to 20,5 GB, cycle Monthly.");
            if (db.RecordedMonthlyLimits()[mac] != (20.5m, "GB")) throw new Exception("Missing quota evidence");
            db.RecordEvent(mac,"QUOTA_CHANGED","Quota set to 30 MB, cycle Daily.");
            if (db.RecordedMonthlyLimits().Count != 0) throw new Exception("Obsolete quota evidence");
            var stamp = DateTime.UtcNow;
            db.RecordSiteVisits([new(mac,"","a.example",stamp), new(mac,"","a.example",stamp,"DNS","Blocked"),
                new(mac,"","a.example",stamp), new(mac,"","b.example",stamp)]);
            var records = db.GetSiteVisitReports();
            if (records.Count != 2 || records.Single(x=>x.Domain=="a.example").Outcome != "Blocked")
                throw new Exception("Batched visit priority");
            var review = db.ReviewHistory(stamp.AddDays(-1),stamp.AddDays(1),mac,true);
            db.RecordSiteVisit(mac,"new.example",stamp.AddSeconds(1));
            void Apply(Action validate) => db.ReviewHistory(stamp.AddDays(-1),stamp.AddDays(1),mac,true,
                delete:true,expected:review,validate:validate);
            int validations=0;
            try { Apply(()=>{if(++validations==2) throw new OperationCanceledException();}); throw new Exception("Expired history operation"); }
            catch (OperationCanceledException) { }
            if (db.GetSiteVisitReports().Count!=3) throw new Exception("Partial history deletion");
            Apply(()=>{});
            if (db.GetSiteVisitReports().Single().Domain!="new.example") throw new Exception("Deleted post-preview visit");
            try { Apply(()=>{}); throw new Exception("Stale history deletion accepted"); }
            catch(DashboardConflictException) { }
            db.ClearSiteVisits(mac);
            using (var batch=new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                batch.Open();
                using var insert=batch.CreateCommand();
                insert.CommandText="""
                    WITH RECURSIVE rows(n) AS (VALUES(1) UNION ALL SELECT n+1 FROM rows WHERE n<10003)
                    INSERT INTO SiteVisits(TimestampUtc,DeviceMac,Domain,Outcome)
                    SELECT $date,$mac,CASE WHEN n<=3 THEN 'first.example' ELSE 'test'||n||'.example' END,
                        CASE WHEN n=1 THEN 'Blocked' ELSE 'Observed' END FROM rows;
                    """;
                insert.Parameters.AddWithValue("$date",stamp.ToUniversalTime().ToString("O"));
                insert.Parameters.AddWithValue("$mac",mac);
                insert.ExecuteNonQuery();
            }
            if(db.GetSiteVisitReports(10000,null,null,mac).Any(r=>r.Domain=="first.example") ||
               db.RankedDomains(null,null,mac).First() is not {Domain:"first.example",QueryCount:3,DeviceCount:1} ||
               db.RankedDomains(null,null,mac,true).Single().QueryCount!=1 ||
               db.RequestedDomains(stamp.AddDays(-1),stamp.AddDays(1),mac,false).Count!=100)
                throw new Exception("Domain ranks truncated at the detail limit");
            db.ClearSiteVisits(mac);
            Console.WriteLine("Bounded dispatcher, shutdown flush and batched history passed");
            db.UpsertDiscoveredDevice(mac,"192.168.1.5");
            db.UpsertDiscoveredDevice(mac,"192.168.1.6");
            db.UpsertDiscoveredDevice(mac,"192.168.1.6");
            if (db.GetEventReports().Count(e=>e.EventType=="IP_CHANGED")!=1) throw new Exception("IP transition report");
            var start = new DateTime(2026,2,1);
            db.RecordUsageSample(mac,10,12,start.AddSeconds(-1).ToUniversalTime());
            db.RecordUsageSample(mac,17,23,start.ToUniversalTime());
            db.RecordUsageSample(mac,3,4,start.AddDays(1).ToUniversalTime());
            if (db.GetUsageForLocalDay(start)!=(17L,23L) ||
                db.GetUsageByDevice(30,mac.ToLowerInvariant(),start,start).Single().TotalBytes!=40)
                throw new Exception("Local day boundary");
            if (db.GetHourlyUsage(24,mac,start.AddDays(-1),start.AddDays(28)).Sum(r=>r.TotalBytes)!=69)
                throw new Exception("Long date range was truncated");
            using (var connection=new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                connection.Open();
                using var session=connection.CreateCommand();
                session.CommandText="INSERT INTO DeviceSessions(DeviceMac,StartedUtc,EndedUtc) VALUES($mac,$a,$b)";
                session.Parameters.AddWithValue("$mac",mac);
                session.Parameters.AddWithValue("$a",start.AddMinutes(-45).ToUniversalTime().ToString("O"));
                session.Parameters.AddWithValue("$b",start.AddMinutes(15).ToUniversalTime().ToString("O"));
                session.ExecuteNonQuery();
            }
            if (db.ConnectedSeconds(start,start,mac)!=900 || db.GetSessionReports(1,start,start,mac).Count!=1 ||
                db.GetSessionReports(1,start.AddDays(1),start.AddDays(1),mac).Count!=0)
                throw new Exception("Cross-midnight session range");
            if (HotspotManager.MainWindow.CsvEscape("أحمد,\"١\"\nسطر")!="\"أحمد,\"\"١\"\"\nسطر\"" ||
                HotspotManager.MainWindow.CsvEscape("\uFEFF  =2+2")!="\"'\uFEFF  =2+2\"")
                throw new Exception("CSV literal or line break lost");
            if (db.PurgeHistory(start,start.AddDays(1),mac,true)!=1 || db.GetUsageForLocalDay(start)!=(0L,0L) ||
                db.GetUsageForLocalDay(start.AddDays(-1))!=(10L,12L) || db.GetDevices().Count!=1 ||
                !db.CheckStorage().StartsWith("ok") || folder.GetFiles("*.bak").Length!=2)
                throw new Exception("Purge scope");
            Console.WriteLine("Legacy migration, snapshots, local boundaries and scoped deletion passed");
        }
        finally { folder.Delete(true); }
    }

    private static void CheckImportJournal(DatabaseService db, string path)
    {
        string file(string name) => Path.Combine(Path.GetDirectoryName(path)!, name);
        var traffic = file("engine-traffic-state.json");
        var access = traffic + ".access.json";
        var quota = file("quota-state.json");
        var engine = new HotspotManager.Engine.TrafficEngine(traffic);
        engine.SetDeviceInternetEnabled("original", true);
        var initial = File.ReadAllBytes(traffic);
        var settings = file("engine-settings.json");
        File.WriteAllText(settings, "previous");
        for (var stop = 0; stop <= 4; stop++)
        {
            var receipt = db.BeginDeviceImport(profile:true);
            try
            {
                db.MergeDeviceRecords([], () =>
                {
                    if (stop >= 1) File.WriteAllText(settings, "replacement");
                    if (stop >= 2) File.WriteAllText(quota, "{}");
                    if (stop >= 3) File.WriteAllText(traffic, "{}");
                    if (stop >= 4) File.WriteAllText(access, """{"Allowed":["new"]}""");
                    throw new IOException("Simulated import interruption");
                }, receipt);
                throw new Exception("Expected aborted transaction");
            }
            catch (IOException ex) when (ex.Message == "Simulated import interruption") { }
            var reopened = new DatabaseService(path);
            reopened.RecoverDeviceImport();
            reopened.RecoverDeviceImport();
            var restored = new HotspotManager.Engine.TrafficEngine(traffic);
            if (File.ReadAllText(settings) != "previous" || File.Exists(quota) || !initial.SequenceEqual(File.ReadAllBytes(traffic)) ||
                !restored.EnsureDevice("original").InternetEnabled || restored.EnsureDevice("new").InternetEnabled)
                throw new Exception($"Import rollback failed at {stop}");
        }
        db.BeginDeviceImport();
        File.WriteAllText(settings, "unrelated");
        db.RecoverDeviceImport();
        if (File.ReadAllText(settings) != "unrelated") throw new Exception("Device rollback affected settings");
        var id = db.BeginDeviceImport();
        db.MergeDeviceRecords([], () => File.WriteAllText(access, """{"Allowed":[]}"""), id);
        new DatabaseService(path).RecoverDeviceImport();
        if (new HotspotManager.Engine.TrafficEngine(traffic).EnsureDevice("original").InternetEnabled)
            throw new Exception("Committed revocation was undone");
        var orphanId=Guid.NewGuid().ToString("N");
        var orphan=Directory.CreateDirectory(file("device-import.done."+orphanId));
        File.WriteAllText(Path.Combine(orphan.FullName,"receipt"),orphanId);
        File.WriteAllText(Path.Combine(orphan.FullName,"engine-settings.json"),"old");
        var unrelated=Directory.CreateDirectory(file("device-import."+Guid.NewGuid().ToString("N")));
        File.WriteAllText(Path.Combine(unrelated.FullName,"keep.txt"),"unrelated");
        db.CleanupImportStaging();
        if(Directory.Exists(orphan.FullName)||!File.Exists(Path.Combine(unrelated.FullName,"keep.txt")))
            throw new Exception("Import cleanup scope");
        var pending = file("device-import.pending");
        Directory.CreateDirectory(pending);
        File.WriteAllText(Path.Combine(pending, "receipt"), Guid.NewGuid().ToString("N"));
        db.CleanupImportStaging();
        try { db.RecoverDeviceImport(); throw new Exception("Unrelated import journal accepted"); }
        catch (InvalidDataException) { }
        if (!Directory.Exists(pending) || new HotspotManager.Engine.TrafficEngine(traffic).EnsureDevice("original").InternetEnabled)
            throw new Exception("An unrelated journal changed access");
        Directory.Delete(pending, true);
        Console.WriteLine("Interrupted and committed device import recovery passed");
    }

    private sealed class CancelledReportRows(CancellationTokenSource source) : IReadOnlyList<string[]>
    {
        public int Count => 2;
        public string[] this[int index] => index == 0 ? ["Header"] : ["Next row"];
        public IEnumerator<string[]> GetEnumerator()
        {
            yield return this[0];
            source.Cancel();
            yield return this[1];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
