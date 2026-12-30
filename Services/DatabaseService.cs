using HotspotManager.Engine;
using System.IO;
using Microsoft.Data.Sqlite;
using HotspotManager.Models;

namespace HotspotManager.Services;

internal sealed record UsageDelta(string Mac, DateTime Hour, long Download, long Upload, DateTime? SampleUtc = null);
internal sealed record SessionDelta(long Id, string Mac, long Download, long Upload);
// Older checkpoints already charged their sessions and have no session deltas.
internal sealed record PendingReports(Guid Id, DateTime RecordedUtc, UsageDelta[] Rows, SessionDelta[]? Sessions = null);

/// <summary>Persistent registry for every hotspot client ever discovered by this app.</summary>
public sealed partial class DatabaseService
{
    private readonly string _dbPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HotspotManager", "hotspot-manager.db");

    public DatabaseService() { }
    private readonly bool _pooling = true;
    internal DatabaseService(string path) { _dbPath = path; _pooling = false; }

    private void Snapshot(SqliteConnection source)
    {
        var name = _dbPath + "." + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff") + ".bak";
        using var copy = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = name, Pooling = false }.ToString());
        copy.Open();
        source.BackupDatabase(copy);
    }

    // A preview records the high-water mark for each table. Rows arriving while
    // the administrator reviews a deletion are never part of that operation.
    internal sealed record HistoryPart(string Table, long Last, int Count);
    private static readonly (string Table,string Stamp,string Device)[] HistoryTables = [
        ("AppEvents","TimestampUtc","DeviceMac"), ("SiteVisits","TimestampUtc","DeviceMac"),
        ("QuotaAlerts","TimestampUtc","DeviceMac"), ("UsageRecords","RecordedAtUtc","DeviceId"),
        ("DeviceSessions","StartedUtc","DeviceMac") ];

    public int PurgeHistory(DateTime from, DateTime until, string? mac, bool backup) =>
        ReviewHistory(from,until,mac,false,backup,true).Sum(p=>p.Count);

    internal HistoryPart[] ReviewHistory(DateTime from, DateTime until, string? mac, bool visitsOnly,
        bool backup = false, bool delete = false, HistoryPart[]? expected = null, Action? validate = null)
    {
        if (until <= from || mac!=null && string.IsNullOrWhiteSpace(mac)) throw new ArgumentException("Invalid scope");
        using var connection = Open();
        if (delete && backup) Snapshot(connection);
        using var tx = connection.BeginTransaction(deferred: !delete);
        var result = new List<HistoryPart>();
        foreach (var (table, stamp, device) in HistoryTables)
        {
            if (visitsOnly && table!="SiteVisits") continue;
            var prior = expected?.Single(p=>p.Table==table);
            using var cmd = connection.CreateCommand();
            cmd.Transaction=tx;
            var where = $" FROM {table} WHERE {stamp} >= $from AND {stamp} < $until"
                + (mac==null ? "" : $" AND UPPER({device})=UPPER($mac)")
                + (table=="DeviceSessions" ? " AND EndedUtc IS NOT NULL" : "")
                + (prior==null ? "" : " AND Id <= $last");
            if (prior!=null) cmd.Parameters.AddWithValue("$last",prior.Last);
            cmd.Parameters.AddWithValue("$from",from.ToUniversalTime().ToString("O"));
            cmd.Parameters.AddWithValue("$until",until.ToUniversalTime().ToString("O"));
            if(mac!=null) cmd.Parameters.AddWithValue("$mac",mac);
            if (!delete)
            {
                cmd.CommandText="SELECT COUNT(*),COALESCE(MAX(Id),0)"+where;
                using var row=cmd.ExecuteReader();
                row.Read();
                result.Add(new(table,row.GetInt64(1),row.GetInt32(0)));
                continue;
            }
            validate?.Invoke();
            cmd.CommandText="DELETE"+where;
            int count=cmd.ExecuteNonQuery();
            if (prior!=null && prior.Count!=count) throw new DashboardConflictException();
            result.Add(new(table,0,count));
        }
        validate?.Invoke();
        tx.Commit();
        return result.ToArray();
    }
    public string CheckStorage()
    {
        using var c=Open();
        using var cmd=c.CreateCommand();
        cmd.CommandText="PRAGMA quick_check(1)";
        return $"{cmd.ExecuteScalar()} · {new FileInfo(_dbPath).Length / 1048576d:F1} MiB";
    }

    public void Initialize()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        var schema = Convert.ToInt32(command.ExecuteScalar());
        if (schema == 0)
        {
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table'";
            if (Convert.ToInt32(command.ExecuteScalar()) > 0) Snapshot(connection);
        }
        command.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS Settings (Key TEXT PRIMARY KEY, Value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS Devices (
                DeviceId TEXT PRIMARY KEY,
                DisplayName TEXT,
                MacAddress TEXT NOT NULL UNIQUE,
                IpAddress TEXT,
                FirstSeenUtc TEXT NOT NULL,
                LastSeenUtc TEXT,
                DetectedName TEXT NOT NULL DEFAULT '',
                ConnectionCount INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS UsageRecords (
                Id INTEGER PRIMARY KEY AUTOINCREMENT, DeviceId TEXT NOT NULL,
                PeriodStartUtc TEXT NOT NULL, BytesReceived INTEGER NOT NULL DEFAULT 0,
                BytesSent INTEGER NOT NULL DEFAULT 0, RecordedAtUtc TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS Quotas (
                Scope TEXT NOT NULL, ScopeId TEXT NOT NULL, Period TEXT NOT NULL,
                LimitBytes INTEGER NOT NULL, Enabled INTEGER NOT NULL DEFAULT 1,
                PRIMARY KEY (Scope, ScopeId, Period)
            );
            CREATE TABLE IF NOT EXISTS DeviceSessions (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                DeviceMac TEXT NOT NULL,
                IpAddress TEXT NOT NULL DEFAULT '',
                StartedUtc TEXT NOT NULL,
                EndedUtc TEXT NULL,
                DownloadBytes INTEGER NOT NULL DEFAULT 0,
                UploadBytes INTEGER NOT NULL DEFAULT 0,
                EndReason TEXT NOT NULL DEFAULT ''
            );
            CREATE INDEX IF NOT EXISTS IX_Devices_NormalizedMac ON Devices(UPPER(MacAddress));
            CREATE INDEX IF NOT EXISTS IX_DeviceSessions_Start ON DeviceSessions(StartedUtc);
            CREATE INDEX IF NOT EXISTS IX_Usage_NormalizedTime ON UsageRecords(UPPER(DeviceId),RecordedAtUtc);
            CREATE INDEX IF NOT EXISTS IX_DeviceSessions_Device_Start ON DeviceSessions(DeviceMac, StartedUtc);
            CREATE INDEX IF NOT EXISTS IX_UsageRecords_Time ON UsageRecords(RecordedAtUtc);
            CREATE INDEX IF NOT EXISTS IX_UsageRecords_Device_Time ON UsageRecords(DeviceId, RecordedAtUtc);
            CREATE TABLE IF NOT EXISTS AppEvents (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TimestampUtc TEXT NOT NULL,
                DeviceMac TEXT NULL,
                EventType TEXT NOT NULL,
                Details TEXT NOT NULL DEFAULT ''
            );
            CREATE INDEX IF NOT EXISTS IX_AppEvents_Access ON AppEvents(UPPER(DeviceMac), Id)
                WHERE DeviceMac IS NOT NULL AND EventType IN ('INTERNET_ALLOWED','INTERNET_BLOCKED');
            CREATE INDEX IF NOT EXISTS IX_AppEvents_Timestamp ON AppEvents(TimestampUtc);
            CREATE TABLE IF NOT EXISTS SiteVisits (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TimestampUtc TEXT NOT NULL,
                DeviceMac TEXT NOT NULL,
                Domain TEXT NOT NULL,
                DetectionMethod TEXT NOT NULL DEFAULT 'DNS query (best effort)',
                Outcome TEXT NOT NULL DEFAULT 'Observed'
            );
            CREATE INDEX IF NOT EXISTS IX_SiteVisits_Time ON SiteVisits(TimestampUtc);
            CREATE INDEX IF NOT EXISTS IX_SiteVisits_Domain ON SiteVisits(Domain);
            CREATE INDEX IF NOT EXISTS IX_SiteVisits_Device_Domain ON SiteVisits(DeviceMac, Domain);
            CREATE TABLE IF NOT EXISTS QuotaAlerts (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TimestampUtc TEXT NOT NULL,
                DeviceMac TEXT NULL,
                Period TEXT NOT NULL DEFAULT 'Global',
                ThresholdPercent INTEGER NOT NULL DEFAULT 100,
                UsedBytes INTEGER NOT NULL DEFAULT 0,
                LimitBytes INTEGER NOT NULL DEFAULT 0,
                Message TEXT NOT NULL DEFAULT ''
            );
            CREATE INDEX IF NOT EXISTS IX_QuotaAlerts_Time ON QuotaAlerts(TimestampUtc);
            CREATE TABLE IF NOT EXISTS WebsiteBlockRules (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Domain TEXT NOT NULL COLLATE NOCASE UNIQUE,
                IsEnabled INTEGER NOT NULL DEFAULT 1,
                ResolvedIpv4Addresses TEXT NOT NULL DEFAULT '',
                CreatedUtc TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();

        // Add columns to databases created by earlier versions without deleting user records.
        using (var check = connection.CreateCommand())
        {
            check.CommandText = "SELECT COUNT(*) FROM pragma_table_info('SiteVisits') WHERE name = 'Outcome' COLLATE NOCASE";
            if (Convert.ToInt64(check.ExecuteScalar()) == 0)
                AddColumn(connection, "ALTER TABLE SiteVisits ADD COLUMN Outcome TEXT NOT NULL DEFAULT 'Observed';");
            check.CommandText = "SELECT COUNT(*) FROM pragma_table_info('SiteVisits') WHERE name = 'IpAddress' COLLATE NOCASE";
            if (Convert.ToInt64(check.ExecuteScalar()) == 0)
                AddColumn(connection, "ALTER TABLE SiteVisits ADD COLUMN IpAddress TEXT NOT NULL DEFAULT '';");
        }
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var migration = connection.CreateCommand())
        {
            migration.CommandText = "PRAGMA table_info(Devices);";
            using var reader = migration.ExecuteReader();
            while (reader.Read()) columns.Add(reader.GetString(1));
        }
        if (!columns.Contains("IpAddress")) AddColumn(connection, "ALTER TABLE Devices ADD COLUMN IpAddress TEXT;");
        if (!columns.Contains("DetectedName")) AddColumn(connection, "ALTER TABLE Devices ADD COLUMN DetectedName TEXT NOT NULL DEFAULT ''; ");
        if (!columns.Contains("ConnectionCount")) AddColumn(connection, "ALTER TABLE Devices ADD COLUMN ConnectionCount INTEGER NOT NULL DEFAULT 0;");
        // Add after legacy columns exist. Seek directly to one device in time order.
        AddColumn(connection, "CREATE INDEX IF NOT EXISTS IX_SiteVisits_DeviceTime ON SiteVisits(UPPER(DeviceMac),TimestampUtc);");
        AddColumn(connection, "CREATE INDEX IF NOT EXISTS IX_SiteVisits_BlockedTime ON SiteVisits(TimestampUtc) WHERE Outcome='Blocked';");
        if (schema == 0) AddColumn(connection, "PRAGMA user_version=1;");
    }

    private static void AddColumn(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    public List<DeviceRow> GetDevices()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COALESCE(DisplayName,''), COALESCE(DetectedName,''), MacAddress,
                   COALESCE(IpAddress,''), FirstSeenUtc, COALESCE(LastSeenUtc,''), COALESCE(ConnectionCount,0)
            FROM Devices
            ORDER BY CASE WHEN COALESCE(DisplayName,'') <> '' THEN DisplayName
                          WHEN COALESCE(DetectedName,'') <> '' THEN DetectedName
                          ELSE MacAddress END COLLATE NOCASE;
            """;
        using var reader = command.ExecuteReader();
        var rows = new List<DeviceRow>();
        while (reader.Read())
        {
            var alias = reader.GetString(0);
            var detectedName = reader.GetString(1);
            rows.Add(new DeviceRow
            {
                UserAlias = alias,
                DetectedName = detectedName,
                DeviceType = !string.IsNullOrWhiteSpace(alias) ? alias :
                    !string.IsNullOrWhiteSpace(detectedName) ? detectedName : "Unknown",
                MacAddress = reader.GetString(2),
                IpAddress = string.IsNullOrWhiteSpace(reader.GetString(3)) ? "—" : reader.GetString(3),
                FirstSeenUtc = reader.GetString(4),
                LastSeenUtc = reader.GetString(5),
                ConnectionCount = reader.GetInt32(6),
                // Online status is runtime state and is deliberately not inferred from a stale IP.
                IsOnline = false
            });
        }
        return rows;
    }

    /// <summary>Imports a MAC remembered by the older traffic engine, even if the client is currently offline.</summary>
    public void EnsureHistoricalDevice(string mac)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Devices
                (DeviceId, DisplayName, MacAddress, IpAddress, FirstSeenUtc, LastSeenUtc, DetectedName, ConnectionCount)
            SELECT $mac, '', $mac, '', 'Unknown', '', '', 0
            WHERE NOT EXISTS (SELECT 1 FROM Devices WHERE UPPER(MacAddress) = UPPER($mac));
            """;
        command.Parameters.AddWithValue("$mac", mac);
        command.ExecuteNonQuery();
    }

    public void UpsertDiscoveredDevice(string mac, string ip, string detectedName = "", bool newConnection = false)
    {
        var now = DateTime.UtcNow.ToString("O");
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var find = connection.CreateCommand();
        find.Transaction = transaction;
        find.CommandText = "SELECT DeviceId,COALESCE(IpAddress,'') FROM Devices WHERE UPPER(MacAddress) = UPPER($mac) LIMIT 1;";
        find.Parameters.AddWithValue("$mac", mac);
        string? existingId=null;
        string previous="";
        using (var row=find.ExecuteReader())
            if (row.Read()) { existingId=row.GetString(0);previous=row.GetString(1); }
        if (System.Net.IPAddress.TryParse(previous,out var before) && System.Net.IPAddress.TryParse(ip,out var after) && !before.Equals(after))
        {
            using var change=connection.CreateCommand();
            change.Transaction=transaction;
            change.CommandText="INSERT INTO AppEvents(TimestampUtc,DeviceMac,EventType,Details) VALUES($now,$mac,'IP_CHANGED',$detail)";
            change.Parameters.AddWithValue("$now",now);
            change.Parameters.AddWithValue("$mac",mac);
            change.Parameters.AddWithValue("$detail",$"{before} → {after}");
            change.ExecuteNonQuery();
        }

        if (existingId is not null)
        {
            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE Devices
                   SET IpAddress = $ip, LastSeenUtc = $now,
                       DetectedName = CASE WHEN $detectedName <> '' THEN $detectedName ELSE COALESCE(DetectedName,'') END,
                       ConnectionCount = COALESCE(ConnectionCount,0) + $newConnection
                 WHERE DeviceId = $id;
                """;
            update.Parameters.AddWithValue("$ip", ip);
            update.Parameters.AddWithValue("$now", now);
            update.Parameters.AddWithValue("$detectedName", detectedName?.Trim() ?? "");
            update.Parameters.AddWithValue("$newConnection", newConnection ? 1 : 0);
            update.Parameters.AddWithValue("$id", existingId);
            update.ExecuteNonQuery();
        }
        else
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO Devices
                    (DeviceId, DisplayName, MacAddress, IpAddress, FirstSeenUtc, LastSeenUtc, DetectedName, ConnectionCount)
                VALUES ($mac, '', $mac, $ip, $now, $now, $detectedName, 1);
                """;
            insert.Parameters.AddWithValue("$mac", mac);
            insert.Parameters.AddWithValue("$ip", ip);
            insert.Parameters.AddWithValue("$now", now);
            insert.Parameters.AddWithValue("$detectedName", detectedName?.Trim() ?? "");
            insert.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public void SaveDeviceName(string mac, string displayName)
    {
        var cleanName = displayName.Trim();
        var now = DateTime.UtcNow.ToString("O");
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var find = connection.CreateCommand();
        find.Transaction = transaction;
        find.CommandText = "SELECT DeviceId FROM Devices WHERE UPPER(MacAddress) = UPPER($mac) LIMIT 1;";
        find.Parameters.AddWithValue("$mac", mac);
        var existingId = find.ExecuteScalar() as string;
        if (existingId is not null)
        {
            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = "UPDATE Devices SET DisplayName = $name WHERE DeviceId = $id;";
            update.Parameters.AddWithValue("$name", cleanName);
            update.Parameters.AddWithValue("$id", existingId);
            update.ExecuteNonQuery();
        }
        else
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO Devices
                    (DeviceId, DisplayName, MacAddress, IpAddress, FirstSeenUtc, LastSeenUtc, DetectedName, ConnectionCount)
                VALUES ($mac, $name, $mac, '', $now, $now, '', 0);
                """;
            insert.Parameters.AddWithValue("$mac", mac);
            insert.Parameters.AddWithValue("$name", cleanName);
            insert.Parameters.AddWithValue("$now", now);
            insert.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    /// <summary>Deletes one device registry row and records tied to its device ID/MAC.</summary>
    public void DeleteDevice(string macAddress)
    {
        if (string.IsNullOrWhiteSpace(macAddress)) throw new ArgumentException("A MAC address is required.", nameof(macAddress));
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        using (var usage = connection.CreateCommand())
        {
            usage.Transaction = transaction;
            usage.CommandText = """
                DELETE FROM UsageRecords
                 WHERE UPPER(DeviceId) = UPPER($mac)
                    OR DeviceId IN (SELECT DeviceId FROM Devices WHERE UPPER(MacAddress) = UPPER($mac));
                """;
            usage.Parameters.AddWithValue("$mac", macAddress);
            usage.ExecuteNonQuery();
        }
        using (var quota = connection.CreateCommand())
        {
            quota.Transaction = transaction;
            quota.CommandText = "DELETE FROM Quotas WHERE UPPER(ScopeId) = UPPER($mac);";
            quota.Parameters.AddWithValue("$mac", macAddress);
            quota.ExecuteNonQuery();
        }
        foreach (var sql in new[] {
            "DELETE FROM DeviceSessions WHERE UPPER(DeviceMac) = UPPER($mac);",
            "DELETE FROM AppEvents WHERE UPPER(COALESCE(DeviceMac,'')) = UPPER($mac);",
            "DELETE FROM SiteVisits WHERE UPPER(DeviceMac) = UPPER($mac);",
            "DELETE FROM QuotaAlerts WHERE UPPER(COALESCE(DeviceMac,'')) = UPPER($mac);"
        })
        {
            using var cleanup = connection.CreateCommand();
            cleanup.Transaction = transaction;
            cleanup.CommandText = sql;
            cleanup.Parameters.AddWithValue("$mac", macAddress);
            cleanup.ExecuteNonQuery();
        }
        using (var device = connection.CreateCommand())
        {
            device.Transaction = transaction;
            device.CommandText = "DELETE FROM Devices WHERE UPPER(MacAddress) = UPPER($mac);";
            device.Parameters.AddWithValue("$mac", macAddress);
            device.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    /// <summary>
    /// Clears device-specific records only. Keeps app Settings rows; global quota/DNS/hotspot configuration
    /// is stored separately and is intentionally not deleted by this operation.
    /// </summary>
    public void DeleteAllDevices()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        foreach (var sql in new[] { "DELETE FROM UsageRecords;", "DELETE FROM Quotas;", "DELETE FROM DeviceSessions;", "DELETE FROM AppEvents WHERE DeviceMac IS NOT NULL;", "DELETE FROM SiteVisits;", "DELETE FROM QuotaAlerts WHERE DeviceMac IS NOT NULL;", "DELETE FROM Devices;" })
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public void StartDeviceSession(string mac, string ipAddress)
    {
        if (string.IsNullOrWhiteSpace(mac)) return;
        var now = DateTime.UtcNow.ToString("O");
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using (var closeOld = connection.CreateCommand())
        {
            closeOld.Transaction = transaction;
            closeOld.CommandText = "UPDATE DeviceSessions SET EndedUtc=$now, EndReason='Recovered before new session' WHERE UPPER(DeviceMac)=UPPER($mac) AND EndedUtc IS NULL;";
            closeOld.Parameters.AddWithValue("$now", now);
            closeOld.Parameters.AddWithValue("$mac", mac);
            closeOld.ExecuteNonQuery();
        }
        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO DeviceSessions(DeviceMac,IpAddress,StartedUtc) VALUES($mac,$ip,$now);";
            insert.Parameters.AddWithValue("$mac", mac);
            insert.Parameters.AddWithValue("$ip", ipAddress ?? "");
            insert.Parameters.AddWithValue("$now", now);
            insert.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public void EndDeviceSession(string mac, string reason)
    {
        if (string.IsNullOrWhiteSpace(mac)) return;
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE DeviceSessions SET EndedUtc=$now, EndReason=$reason WHERE UPPER(DeviceMac)=UPPER($mac) AND EndedUtc IS NULL;";
        command.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$reason", reason ?? "Disconnected");
        command.Parameters.AddWithValue("$mac", mac);
        command.ExecuteNonQuery();
    }

    public void CloseAllOpenSessions(string reason)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE DeviceSessions SET EndedUtc=$now, EndReason=$reason WHERE EndedUtc IS NULL;";
        command.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$reason", reason ?? "Closed");
        command.ExecuteNonQuery();
    }

    public void RecoverOpenSessionsAtStartup()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        var now = DateTime.UtcNow.ToString("O");
        command.CommandText = "UPDATE DeviceSessions SET EndedUtc=$now, EndReason='Application restarted or closed unexpectedly' WHERE EndedUtc IS NULL;";
        command.Parameters.AddWithValue("$now", now);
        command.ExecuteNonQuery();
    }

    internal Dictionary<string, long> ActiveSessionIds()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT DeviceMac, MAX(Id) FROM DeviceSessions WHERE EndedUtc IS NULL GROUP BY UPPER(DeviceMac)";
        using var reader = command.ExecuteReader();
        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read()) result[reader.GetString(0)] = reader.GetInt64(1);
        return result;
    }

    public void RecordUsageSample(string mac, long downloadBytes, long uploadBytes, DateTime timestampUtc)
    {
        var hour = timestampUtc.AddTicks(-(timestampUtc.Ticks % TimeSpan.TicksPerHour));
        RecordUsageBatch([new(mac, hour, downloadBytes, uploadBytes)], timestampUtc);
    }

    internal void CommitReports(PendingReports pending) =>
        RecordUsageBatch(pending.Rows, pending.RecordedUtc, pending.Id, pending.Sessions);

    private void RecordUsageBatch(UsageDelta[] batch, DateTime now, Guid? receipt = null, SessionDelta[]? sessions = null)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // The single writer keeps only one unacknowledged batch in quota-state.
        // Commit its receipt in the same transaction as its rows.
        if (receipt is Guid id)
        {
            command.CommandText = """
                INSERT INTO Settings(Key,Value) VALUES('LastUsageBatch',$id)
                ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value WHERE Value<>excluded.Value
                """;
            command.Parameters.AddWithValue("$id", id.ToString("N"));
            if (command.ExecuteNonQuery() == 0) return;
        }
        command.CommandText = "INSERT INTO UsageRecords(DeviceId,PeriodStartUtc,BytesReceived,BytesSent,RecordedAtUtc) VALUES($mac,$period,$down,$up,$now);";
        foreach (var (mac, hour, down, up, captured) in batch)
        {
            if (string.IsNullOrWhiteSpace(mac) || (down <= 0 && up <= 0)) continue;
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$mac", mac);
            command.Parameters.AddWithValue("$period", hour.ToString("O"));
            command.Parameters.AddWithValue("$down", Math.Max(0, down));
            command.Parameters.AddWithValue("$up", Math.Max(0, up));
            command.Parameters.AddWithValue("$now", (captured ?? (now >= hour && now < hour.AddHours(1) ? now : hour)).ToString("O"));
            command.ExecuteNonQuery();
        }
        // A device may reconnect before the batch flushes. Never charge its new session.
        command.CommandText = """
            UPDATE DeviceSessions SET DownloadBytes=DownloadBytes+$down, UploadBytes=UploadBytes+$up
            WHERE Id=$id AND UPPER(DeviceMac)=UPPER($mac)
            """;
        foreach (var session in sessions ?? [])
        {
            command.Parameters.Clear();
            command.Parameters.AddWithValue("$id", session.Id);
            command.Parameters.AddWithValue("$mac", session.Mac);
            command.Parameters.AddWithValue("$down", Math.Max(0, session.Download));
            command.Parameters.AddWithValue("$up", Math.Max(0, session.Upload));
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public void EditFullRule(long id, string domain)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE WebsiteBlockRules SET Domain=$domain,ResolvedIpv4Addresses='' WHERE Id=$id";
        command.Parameters.AddWithValue("$domain", domain);
        command.Parameters.AddWithValue("$id", id);
        if (command.ExecuteNonQuery()!=1) throw new InvalidOperationException("Rule not found");
    }

    // Review only. Never infer permission from traffic, connection or quota records.
    internal HashSet<string> LastAllowedDevices()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT DeviceMac FROM AppEvents WHERE EventType='INTERNET_ALLOWED' AND Id IN (
                SELECT MAX(Id) FROM AppEvents WHERE DeviceMac IS NOT NULL
                AND EventType IN ('INTERNET_ALLOWED','INTERNET_BLOCKED') GROUP BY UPPER(DeviceMac)
            )
            """;
        using var reader = command.ExecuteReader();
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read()) result.Add(reader.GetString(0));
        return result;
    }

    public void RecordEvent(string? mac, string eventType, string details)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO AppEvents(TimestampUtc,DeviceMac,EventType,Details) VALUES($time,$mac,$type,$details);";
        command.Parameters.AddWithValue("$time", DateTime.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$mac", string.IsNullOrWhiteSpace(mac) ? DBNull.Value : mac);
        command.Parameters.AddWithValue("$type", eventType ?? "Event");
        command.Parameters.AddWithValue("$details", details ?? "");
        command.ExecuteNonQuery();
    }

    public List<WebsiteBlockRule> GetWebsiteBlockRules()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Domain, IsEnabled, ResolvedIpv4Addresses FROM WebsiteBlockRules ORDER BY Domain COLLATE NOCASE;";
        using var reader = command.ExecuteReader();
        var rows = new List<WebsiteBlockRule>();
        while (reader.Read())
        {
            rows.Add(new WebsiteBlockRule
            {
                Id = reader.GetInt64(0),
                Domain = reader.GetString(1),
                IsEnabled = reader.GetInt32(2) != 0,
                ResolvedIpv4Addresses = reader.IsDBNull(3) ? string.Empty : reader.GetString(3)
            });
        }
        return rows;
    }

    public long AddWebsiteBlockRule(string domain)
    {
        if (string.IsNullOrWhiteSpace(domain)) throw new ArgumentException("A website domain is required.", nameof(domain));
        var normalized = domain.Trim().ToLowerInvariant();
        using var connection = Open();
        using (var insert = connection.CreateCommand())
        {
            insert.CommandText = "INSERT INTO WebsiteBlockRules(Domain, IsEnabled, ResolvedIpv4Addresses, CreatedUtc) VALUES($domain, 1, '', $created) ON CONFLICT(Domain) DO UPDATE SET IsEnabled = 1;";
            insert.Parameters.AddWithValue("$domain", normalized);
            insert.Parameters.AddWithValue("$created", DateTime.UtcNow.ToString("O"));
            insert.ExecuteNonQuery();
        }
        using var find = connection.CreateCommand();
        find.CommandText = "SELECT Id FROM WebsiteBlockRules WHERE Domain = $domain COLLATE NOCASE LIMIT 1;";
        find.Parameters.AddWithValue("$domain", normalized);
        return Convert.ToInt64(find.ExecuteScalar());
    }

    public void SetWebsiteBlockRuleEnabled(long id, bool enabled)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE WebsiteBlockRules SET IsEnabled = $enabled WHERE Id = $id;";
        command.Parameters.AddWithValue("$enabled", enabled ? 1 : 0);
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public void UpdateWebsiteBlockRuleResolvedAddresses(long id, IEnumerable<string> ipv4Addresses)
    {
        var safeAddresses = ipv4Addresses
            .Where(value => System.Net.IPAddress.TryParse(value, out var address) && HotspotManager.Engine.NetworkPolicy.Usable(address))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase);
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE WebsiteBlockRules SET ResolvedIpv4Addresses = $addresses WHERE Id = $id;";
        command.Parameters.AddWithValue("$addresses", string.Join(";", safeAddresses));
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public void DeleteWebsiteBlockRule(long id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM WebsiteBlockRules WHERE Id = $id;";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public int ClearSiteVisits(string? mac)
    {
        using var connection = Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = mac == null ? "DELETE FROM SiteVisits;" : "DELETE FROM SiteVisits WHERE DeviceMac = $mac COLLATE NOCASE;";
        if (mac != null) cmd.Parameters.AddWithValue("$mac", mac);
        return cmd.ExecuteNonQuery();
    }

    public void MergeDeviceRecords(IEnumerable<DeviceRow> devices, Action savePolicies, string importId, Dictionary<string,bool>? rules = null)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            INSERT INTO Devices(DeviceId, MacAddress, DisplayName, DetectedName, IpAddress, FirstSeenUtc, LastSeenUtc, ConnectionCount)
            VALUES($mac,$mac,$alias,$name,$ip,$first,$last,$count)
            ON CONFLICT(MacAddress) DO UPDATE SET DisplayName=excluded.DisplayName,
                DetectedName=excluded.DetectedName, ConnectionCount=MAX(Devices.ConnectionCount,excluded.ConnectionCount);
            """;
        foreach (var d in devices)
        {
            cmd.Parameters.Clear();
            cmd.Parameters.AddWithValue("$mac", d.MacAddress);
            cmd.Parameters.AddWithValue("$alias", d.UserAlias);
            cmd.Parameters.AddWithValue("$name", d.DetectedName);
            cmd.Parameters.AddWithValue("$ip", d.IpAddress);
            cmd.Parameters.AddWithValue("$first", d.FirstSeenUtc);
            cmd.Parameters.AddWithValue("$last", d.LastSeenUtc);
            cmd.Parameters.AddWithValue("$count", d.ConnectionCount);
            cmd.ExecuteNonQuery();
        }
        if (rules != null)
        {
            cmd.CommandText = "INSERT INTO WebsiteBlockRules(Domain, IsEnabled, CreatedUtc) VALUES($domain,$enabled,$created) ON CONFLICT(Domain) DO UPDATE SET IsEnabled=excluded.IsEnabled";
            foreach (var (domain,enabled) in rules)
            {
                cmd.Parameters.Clear();
                cmd.Parameters.AddWithValue("$domain",domain);
                cmd.Parameters.AddWithValue("$enabled",enabled);
                cmd.Parameters.AddWithValue("$created",DateTime.UtcNow.ToString("O"));
                cmd.ExecuteNonQuery();
            }
        }
        cmd.Parameters.Clear();
        cmd.CommandText = "INSERT OR REPLACE INTO Settings(Key,Value) VALUES('LastDeviceImport',$id)";
        cmd.Parameters.AddWithValue("$id", importId);
        cmd.ExecuteNonQuery();
        savePolicies();
        transaction.Commit();
    }

    public void RecordSiteVisit(string mac, string domain, DateTime timestampUtc, string method = "DNS query (best effort)", string outcome = "Observed", string? ipAddress = null)
        => RecordSiteVisits([new(mac, ipAddress ?? "", domain, timestampUtc, method, outcome)]);

    internal void RecordSiteVisits(IEnumerable<SiteVisitDetectedEventArgs> visits)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        foreach (var visit in visits)
        {
            command.Parameters.Clear();
            MergeVisit(command, visit.MacAddress, visit.Domain, visit.TimestampUtc, visit.Method, visit.Outcome, visit.IpAddress);
        }
        transaction.Commit();
    }

    // Fold DNS, TLS and enforcement signals for one attempt into the strongest result.
    private static void MergeVisit(SqliteCommand command, string mac, string domain, DateTime timestampUtc,
        string method, string outcome, string? ipAddress)
    {
        if (string.IsNullOrWhiteSpace(mac) || string.IsNullOrWhiteSpace(domain)) return;
        command.CommandText = """
            SELECT Id, Outcome FROM SiteVisits WHERE DeviceMac=$mac AND Domain=$domain
              AND ($ip='' OR IpAddress='' OR IpAddress=$ip)
              AND TimestampUtc BETWEEN $since AND $until ORDER BY Id DESC LIMIT 1;
            """;
        var ip = System.Net.IPAddress.TryParse(ipAddress,out var parsed) && !parsed.Equals(System.Net.IPAddress.Any)
            ? parsed.ToString() : "";
        command.Parameters.AddWithValue("$ip",ip);
        command.Parameters.AddWithValue("$since", timestampUtc.AddSeconds(-30).ToString("O"));
        command.Parameters.AddWithValue("$until", timestampUtc.AddSeconds(30).ToString("O"));
        command.Parameters.AddWithValue("$time", timestampUtc.ToString("O"));
        command.Parameters.AddWithValue("$mac", mac);
        command.Parameters.AddWithValue("$domain", domain.ToLowerInvariant());
        command.Parameters.AddWithValue("$method", method);
        command.Parameters.AddWithValue("$outcome", outcome);
        long? id = null;
        using (var reader = command.ExecuteReader())
        {
            if (reader.Read())
            {
                static int Rank(string value) => value switch { "Blocked" => 3, "Filter applied" => 2, "Rule match" => 1, _ => 0 };
                if (Rank(reader.GetString(1)) >= Rank(outcome)) return;
                id = reader.GetInt64(0);
            }
        }
        if (id.HasValue) command.Parameters.AddWithValue("$id", id.Value);
        command.CommandText = id.HasValue
            ? "UPDATE SiteVisits SET IpAddress=COALESCE(NULLIF($ip,''),IpAddress),DetectionMethod=$method,Outcome=$outcome WHERE Id=$id;"
            : "INSERT INTO SiteVisits(TimestampUtc,DeviceMac,Domain,DetectionMethod,Outcome,IpAddress) VALUES($time,$mac,$domain,$method,$outcome,$ip);";
        command.ExecuteNonQuery();
    }

    public void RecordQuotaAlert(string? mac, string period, int thresholdPercent, long usedBytes, long limitBytes, string message)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO QuotaAlerts(TimestampUtc,DeviceMac,Period,ThresholdPercent,UsedBytes,LimitBytes,Message) VALUES($time,$mac,$period,$threshold,$used,$limit,$message);";
        command.Parameters.AddWithValue("$time", DateTime.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$mac", string.IsNullOrWhiteSpace(mac) ? DBNull.Value : mac);
        command.Parameters.AddWithValue("$period", period ?? "Global");
        command.Parameters.AddWithValue("$threshold", thresholdPercent);
        command.Parameters.AddWithValue("$used", Math.Max(0, usedBytes));
        command.Parameters.AddWithValue("$limit", Math.Max(0, limitBytes));
        command.Parameters.AddWithValue("$message", message ?? "");
        command.ExecuteNonQuery();
    }

    private static void BindReportRange(SqliteCommand command, DateTime? from, DateTime? to, string? mac)
    {
        command.Parameters.AddWithValue("$start", from?.Date.ToUniversalTime().ToString("O") ?? "");
        command.Parameters.AddWithValue("$end", to?.Date.AddDays(1).ToUniversalTime().ToString("O") ?? "Z");
        command.Parameters.AddWithValue("$device", string.IsNullOrWhiteSpace(mac) ? (object)DBNull.Value : mac);
    }

    public List<ConnectionSessionReportRow> GetSessionReports(int limit = 1000, DateTime? from = null, DateTime? to = null, string? mac = null)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT s.Id, COALESCE(NULLIF(d.DisplayName,''),NULLIF(d.DetectedName,''),s.DeviceMac), s.DeviceMac, s.IpAddress,
                   s.StartedUtc, COALESCE(s.EndedUtc,''), s.DownloadBytes, s.UploadBytes, s.EndReason
            FROM DeviceSessions s LEFT JOIN Devices d ON UPPER(d.MacAddress)=UPPER(s.DeviceMac)
            WHERE s.StartedUtc >= $start AND s.StartedUtc < $end
              AND ($device IS NULL OR UPPER(s.DeviceMac)=UPPER($device))
            ORDER BY s.StartedUtc DESC, s.Id DESC LIMIT $limit;
            """;
        BindReportRange(command, from, to, mac);
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 5000));
        using var reader = command.ExecuteReader();
        var rows = new List<ConnectionSessionReportRow>();
        while (reader.Read())
        {
            var start = ParseUtc(reader.GetString(4));
            var endText = reader.GetString(5);
            var end = string.IsNullOrWhiteSpace(endText) ? DateTime.UtcNow : ParseUtc(endText);
            var down = reader.GetInt64(6); var up = reader.GetInt64(7);
            rows.Add(new ConnectionSessionReportRow { Id=reader.GetInt64(0), DeviceName=reader.GetString(1), MacAddress=reader.GetString(2), IpAddress=reader.GetString(3),
                Started=start.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"), Ended=string.IsNullOrWhiteSpace(endText) ? "In progress" : end.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                Duration=FormatDuration(end-start), Download=FormatBytes(down), Upload=FormatBytes(up), Total=FormatBytes(down+up), Result=string.IsNullOrWhiteSpace(endText) ? "CONNECTED" : reader.GetString(8) });
        }
        return rows;
    }

    public List<EventReportRow> GetEventReports(int limit = 2000, DateTime? from = null, DateTime? to = null, string? mac = null)
    {
        using var connection = Open(); using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT e.Id,e.TimestampUtc,COALESCE(NULLIF(d.DisplayName,''),NULLIF(d.DetectedName,''),COALESCE(e.DeviceMac,'Hotspot')),
                   COALESCE(e.DeviceMac,''),e.EventType,e.Details
            FROM AppEvents e LEFT JOIN Devices d ON UPPER(d.MacAddress)=UPPER(e.DeviceMac)
            WHERE e.TimestampUtc >= $start AND e.TimestampUtc < $end
              AND ($device IS NULL OR UPPER(e.DeviceMac)=UPPER($device))
            ORDER BY e.TimestampUtc DESC, e.Id DESC LIMIT $limit;
            """;
        BindReportRange(command, from, to, mac);
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 10000));
        using var reader=command.ExecuteReader(); var rows=new List<EventReportRow>();
        while(reader.Read()) rows.Add(new EventReportRow { Id=reader.GetInt64(0), Timestamp=FormatTimestamp(reader.GetString(1)), DeviceName=reader.GetString(2), MacAddress=reader.GetString(3), EventType=reader.GetString(4), Details=reader.GetString(5) });
        return rows;
    }

    public long ConnectedSeconds(DateTime from, DateTime to, string? mac)
    {
        // Intersect each session with the requested interval, including sessions
        // that began before the lower bound. Concurrent devices contribute separately.
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COALESCE(SUM(MAX(0, unixepoch(MIN(COALESCE(EndedUtc,$now),$end,$now))
                                    - unixepoch(MAX(StartedUtc,$start)))),0)
            FROM DeviceSessions
            WHERE StartedUtc < $end AND (EndedUtc IS NULL OR EndedUtc > $start)
              AND ($device IS NULL OR UPPER(DeviceMac)=UPPER($device));
            """;
        BindReportRange(command,from,to,mac);
        command.Parameters.AddWithValue("$now",DateTime.UtcNow.ToString("O"));
        return Convert.ToInt64(command.ExecuteScalar());
    }

    internal string[] RecordedIconHosts(string[] hosts)
    {
        using var connection=Open();
        using var command=connection.CreateCommand();
        command.CommandText="""
            SELECT DISTINCT Domain FROM SiteVisits
            WHERE Domain IN (SELECT value FROM json_each($hosts));
            """;
        command.Parameters.AddWithValue("$hosts",System.Text.Json.JsonSerializer.Serialize(hosts));
        using var reader=command.ExecuteReader();
        var found=new List<string>();
        while(reader.Read())found.Add(reader.GetString(0));
        return found.ToArray();
    }

    public List<object> RequestedDomains(DateTime from, DateTime to, string? mac, bool blockedOnly)
    {
        using var connection=Open();
        using var command=connection.CreateCommand();
        command.CommandText="""
            SELECT Domain,COUNT(*),COUNT(DISTINCT UPPER(DeviceMac))
            FROM SiteVisits
            WHERE TimestampUtc >= $start AND TimestampUtc < $end
              AND ($device IS NULL OR UPPER(DeviceMac)=UPPER($device))
              AND ($blocked=0 OR Outcome='Blocked')
            GROUP BY Domain COLLATE NOCASE ORDER BY COUNT(*) DESC,Domain LIMIT 100;
            """;
        BindReportRange(command,from,to,mac);
        command.Parameters.AddWithValue("$blocked",blockedOnly);
        using var reader=command.ExecuteReader();
        var result=new List<object>();
        while(reader.Read())result.Add(new { domain=reader.GetString(0), requests=reader.GetInt64(1), devices=reader.GetInt64(2) });
        return result;
    }

    public List<SiteVisitReportRow> GetSiteVisitReports(int limit = 2000, DateTime? from = null, DateTime? to = null, string? mac = null, bool blockedOnly = false)
    {
        using var connection = Open(); using var command = connection.CreateCommand();
        var deviceClause=string.IsNullOrWhiteSpace(mac) ? "" : " AND UPPER(v.DeviceMac)=UPPER($device)";
        var statusClause=blockedOnly ? " AND v.Outcome='Blocked'" : "";
        command.CommandText = $"""
            SELECT v.Id,v.TimestampUtc,COALESCE(NULLIF(d.DisplayName,''),NULLIF(d.DetectedName,''),v.DeviceMac),v.DeviceMac,v.Domain,v.DetectionMethod,v.Outcome,v.IpAddress
            FROM SiteVisits v LEFT JOIN Devices d ON UPPER(d.MacAddress)=UPPER(v.DeviceMac)
            WHERE v.TimestampUtc >= $start AND v.TimestampUtc < $end
              {deviceClause}{statusClause}
            ORDER BY v.TimestampUtc DESC, v.Id DESC LIMIT $limit;
            """;
        BindReportRange(command, from, to, mac);
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 10000));
        using var reader=command.ExecuteReader(); var rows=new List<SiteVisitReportRow>();
        while(reader.Read()) rows.Add(new SiteVisitReportRow { Id=reader.GetInt64(0), RequestedUtc=ParseUtc(reader.GetString(1)), Timestamp=FormatTimestamp(reader.GetString(1)), DeviceName=reader.GetString(2), MacAddress=reader.GetString(3), Domain=reader.GetString(4), DetectionMethod=reader.GetString(5), Outcome=reader.GetString(6), IpAddress=reader.GetString(7) });
        return rows;
    }

    public List<QuotaAlertReportRow> GetQuotaAlertReports(int limit = 1000, DateTime? from = null, DateTime? to = null, string? mac = null)
    {
        using var connection = Open(); using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT q.Id,q.TimestampUtc,COALESCE(NULLIF(d.DisplayName,''),NULLIF(d.DetectedName,''),COALESCE(q.DeviceMac,'Global hotspot')),
                   COALESCE(q.DeviceMac,''),q.Period,q.ThresholdPercent,q.UsedBytes,q.LimitBytes,q.Message
            FROM QuotaAlerts q LEFT JOIN Devices d ON UPPER(d.MacAddress)=UPPER(q.DeviceMac)
            WHERE q.TimestampUtc >= $start AND q.TimestampUtc < $end
              AND ($device IS NULL OR UPPER(q.DeviceMac)=UPPER($device))
            ORDER BY q.TimestampUtc DESC, q.Id DESC LIMIT $limit;
            """;
        BindReportRange(command, from, to, mac);
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 5000));
        using var reader=command.ExecuteReader(); var rows=new List<QuotaAlertReportRow>();
        while(reader.Read()) rows.Add(new QuotaAlertReportRow { Id=reader.GetInt64(0), Timestamp=FormatTimestamp(reader.GetString(1)), DeviceName=reader.GetString(2), MacAddress=reader.GetString(3), Period=reader.GetString(4), Level=reader.GetInt32(5)+"%", Used=FormatBytes(reader.GetInt64(6)), Limit=FormatBytes(reader.GetInt64(7)), Message=reader.GetString(8) });
        return rows;
    }

    public List<UsageByDeviceReportRow> GetUsageByDevice(int days = 30, string? deviceMac = null, DateTime? fromLocalDate = null, DateTime? toLocalDate = null)
    {
        var effectiveDays = Math.Clamp(days, 1, 365);
        var sinceUtc = fromLocalDate.HasValue
            ? fromLocalDate.Value.Date.ToUniversalTime()
            : toLocalDate.HasValue
                ? toLocalDate.Value.Date.AddDays(1 - effectiveDays).ToUniversalTime()
                : DateTime.Today.AddDays(1-effectiveDays).ToUniversalTime();
        var untilUtc = toLocalDate.HasValue ? toLocalDate.Value.Date.AddDays(1).ToUniversalTime() : (DateTime?)null;
        using var connection = Open(); using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT u.DeviceId,COALESCE(NULLIF(d.DisplayName,''),NULLIF(d.DetectedName,''),u.DeviceId),SUM(u.BytesReceived),SUM(u.BytesSent)
            FROM UsageRecords u LEFT JOIN Devices d ON UPPER(d.MacAddress)=UPPER(u.DeviceId)
            WHERE u.RecordedAtUtc >= $since
              AND ($until IS NULL OR u.RecordedAtUtc < $until)
              AND ($mac IS NULL OR UPPER(u.DeviceId)=UPPER($mac))
            GROUP BY u.DeviceId ORDER BY (SUM(u.BytesReceived)+SUM(u.BytesSent)) DESC;
            """;
        command.Parameters.AddWithValue("$since", sinceUtc.ToString("O"));
        command.Parameters.AddWithValue("$until", untilUtc.HasValue ? untilUtc.Value.ToString("O") : (object)DBNull.Value);
        command.Parameters.AddWithValue("$mac", string.IsNullOrWhiteSpace(deviceMac) ? (object)DBNull.Value : deviceMac);
        using var reader = command.ExecuteReader(); var rows = new List<UsageByDeviceReportRow>();
        while (reader.Read()) { var down = reader.GetInt64(2); var up = reader.GetInt64(3); rows.Add(new UsageByDeviceReportRow { MacAddress = reader.GetString(0), DeviceName = reader.GetString(1), Download = FormatBytes(down), Upload = FormatBytes(up), Total = FormatBytes(down + up), TotalBytes = down + up }); }
        return rows;
    }

    public List<HourlyUsageReportRow> GetHourlyUsage(int hours = 24, string? deviceMac = null, DateTime? fromLocalDate = null, DateTime? toLocalDate = null)
    {
        var requestedHours = Math.Clamp(hours, 1, 168);
        DateTime fromLocal;
        DateTime untilLocal;
        if (fromLocalDate.HasValue || toLocalDate.HasValue)
        {
            untilLocal = toLocalDate.HasValue ? toLocalDate.Value.Date.AddDays(1) : DateTime.Now;
            fromLocal = fromLocalDate.HasValue ? fromLocalDate.Value.Date : untilLocal.AddHours(-requestedHours);
            if (untilLocal <= fromLocal) return new List<HourlyUsageReportRow>();

        }
        else
        {
            untilLocal = DateTime.Now;
            fromLocal = untilLocal.AddHours(-requestedHours);
        }

        var startUtc = fromLocal.ToUniversalTime();
        var endUtc = untilLocal.ToUniversalTime();
        var buckets = new SortedDictionary<DateTime, HourlyUsageReportRow>();
        var firstHour = new DateTime(fromLocal.Year, fromLocal.Month, fromLocal.Day, fromLocal.Hour, 0, 0);
        var lastHour = new DateTime(untilLocal.Year, untilLocal.Month, untilLocal.Day, untilLocal.Hour, 0, 0);
        for (var hour = firstHour; hour <= lastHour && hour < untilLocal && (untilLocal-fromLocal).TotalDays <= 366; hour = hour.AddHours(1))
            buckets[hour] = new HourlyUsageReportRow { HourLocal = hour, HourLabel = hour.ToString("MM-dd HH:mm") };

        using var connection = Open(); using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT RecordedAtUtc,BytesReceived,BytesSent FROM UsageRecords
            WHERE RecordedAtUtc >= $from AND RecordedAtUtc < $until
              AND ($mac IS NULL OR UPPER(DeviceId)=UPPER($mac));
            """;
        command.Parameters.AddWithValue("$from", startUtc.ToString("O"));
        command.Parameters.AddWithValue("$until", endUtc.ToString("O"));
        command.Parameters.AddWithValue("$mac", string.IsNullOrWhiteSpace(deviceMac) ? (object)DBNull.Value : deviceMac);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var utc = ParseUtc(reader.GetString(0)); var local = utc.ToLocalTime();
            var hour = new DateTime(local.Year, local.Month, local.Day, local.Hour, 0, 0);
            if (!buckets.TryGetValue(hour, out var row))
            {

                row = new HourlyUsageReportRow { HourLocal = hour, HourLabel = hour.ToString("MM-dd HH:mm") };
                buckets[hour] = row;
            }
            row.DownloadBytes += reader.GetInt64(1); row.UploadBytes += reader.GetInt64(2);
        }
        return buckets.Values.OrderBy(r => r.HourLocal).ToList();
    }

    internal Dictionary<string, (decimal Value, string Unit)> RecordedMonthlyLimits()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        // The latest change wins even if it is a different cycle or unreadable.
        // Use event IDs so moving the system clock cannot select an older policy.
        command.CommandText = """
            SELECT UPPER(e.DeviceMac), e.Details FROM AppEvents e
            JOIN (SELECT MAX(Id) AS LastId FROM AppEvents WHERE EventType='QUOTA_CHANGED'
                  AND DeviceMac IS NOT NULL GROUP BY UPPER(DeviceMac)) last ON e.Id=last.LastId
            JOIN Devices d ON UPPER(d.MacAddress)=UPPER(e.DeviceMac);
            """;
        using var reader = command.ExecuteReader();
        var result = new Dictionary<string, (decimal, string)>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read())
        {
            var parts = reader.GetString(1).Split(' ');
            if (parts is not ["Quota", "set", "to", var number, "MB," or "GB,", "cycle", "Monthly."]) continue;
            var value = number.Replace(',', '.').Replace('٫', '.');
            if (decimal.TryParse(value, System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out var limit) && limit is > 0 and <= 100000000)
                result[reader.GetString(0)] = (limit, parts[4][..2]);
        }
        return result;
    }

    internal bool HasMonthlyReset(DateTime start)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT EXISTS(SELECT 1 FROM AppEvents WHERE EventType='MONTHLY_USAGE_RESET'
                AND TimestampUtc >= $from AND TimestampUtc < $until);
            """;
        command.Parameters.AddWithValue("$from", start.ToUniversalTime().ToString("O"));
        command.Parameters.AddWithValue("$until", start.AddMonths(1).ToUniversalTime().ToString("O"));
        return Convert.ToInt64(command.ExecuteScalar()) != 0;
    }

    public Dictionary<string, long> GetDeviceTotalsSince(DateTime localStart, DateTime? until=null)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT UPPER(DeviceId), SUM(BytesReceived + BytesSent)
            FROM UsageRecords WHERE RecordedAtUtc >= $from AND RecordedAtUtc < $until GROUP BY UPPER(DeviceId);
            """;
        command.Parameters.AddWithValue("$from", localStart.ToUniversalTime().ToString("O"));
        command.Parameters.AddWithValue("$until",until?.ToUniversalTime().ToString("O")??"9999");
        var totals = new Dictionary<string, long>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) totals[reader.GetString(0)] = reader.GetInt64(1);
        return totals;
    }

    public (long DownloadBytes, long UploadBytes) GetUsageForLocalDay(DateTime localDate)
    {
        var fromUtc = localDate.Date.ToUniversalTime();
        var untilUtc = localDate.Date.AddDays(1).ToUniversalTime();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COALESCE(SUM(BytesReceived),0), COALESCE(SUM(BytesSent),0) FROM UsageRecords WHERE RecordedAtUtc >= $from AND RecordedAtUtc < $until;";
        command.Parameters.AddWithValue("$from", fromUtc.ToString("O"));
        command.Parameters.AddWithValue("$until", untilUtc.ToString("O"));
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return (0, 0);
        return (reader.GetInt64(0), reader.GetInt64(1));
    }

    public List<TopDomainReportRow> GetTopDomains(int days = 1, int limit = 10)
    {
        var sinceLocal = DateTime.Now.Date.AddDays(-Math.Clamp(days, 1, 365) + 1);
        var untilLocal = DateTime.Now.Date.AddDays(1);
        var fromUtc = sinceLocal.ToUniversalTime();
        var untilUtc = untilLocal.ToUniversalTime();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT MIN(Domain), COUNT(*), COUNT(DISTINCT DeviceMac), MAX(TimestampUtc)
              FROM SiteVisits
             WHERE TimestampUtc >= $from AND TimestampUtc < $until
               AND TRIM(Domain) <> ''
             GROUP BY LOWER(Domain)
             ORDER BY COUNT(*) DESC, LOWER(MIN(Domain)) ASC
             LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$from", fromUtc.ToString("O"));
        command.Parameters.AddWithValue("$until", untilUtc.ToString("O"));
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 100));
        using var reader = command.ExecuteReader();
        var rows = new List<TopDomainReportRow>();
        while (reader.Read())
        {
            rows.Add(new TopDomainReportRow
            {
                Domain = reader.GetString(0),
                QueryCount = reader.GetInt64(1),
                DeviceCount = reader.GetInt32(2),
                LastSeen = FormatTimestamp(reader.GetString(3))
            });
        }
        return rows;
    }

    public long GetEventCountSince(DateTime sinceUtc)
    {
        using var connection=Open(); using var command=connection.CreateCommand(); command.CommandText="SELECT COUNT(*) FROM AppEvents WHERE TimestampUtc >= $since;"; command.Parameters.AddWithValue("$since",sinceUtc.ToString("O")); return Convert.ToInt64(command.ExecuteScalar());
    }

    public long GetSessionCountSince(DateTime sinceUtc)
    {
        using var connection=Open(); using var command=connection.CreateCommand(); command.CommandText="SELECT COUNT(*) FROM DeviceSessions WHERE StartedUtc >= $since;"; command.Parameters.AddWithValue("$since",sinceUtc.ToString("O")); return Convert.ToInt64(command.ExecuteScalar());
    }

    public long GetSiteVisitCountSince(DateTime sinceUtc)
    {
        using var connection=Open(); using var command=connection.CreateCommand(); command.CommandText="SELECT COUNT(*) FROM SiteVisits WHERE TimestampUtc >= $since;"; command.Parameters.AddWithValue("$since",sinceUtc.ToString("O")); return Convert.ToInt64(command.ExecuteScalar());
    }

    public long GetQuotaAlertCountSince(DateTime sinceUtc)
    {
        using var connection=Open(); using var command=connection.CreateCommand(); command.CommandText="SELECT COUNT(*) FROM QuotaAlerts WHERE TimestampUtc >= $since;"; command.Parameters.AddWithValue("$since",sinceUtc.ToString("O")); return Convert.ToInt64(command.ExecuteScalar());
    }

    private static DateTime ParseUtc(string value)
    {
        if (DateTime.TryParse(value, null, System.Globalization.DateTimeStyles.RoundtripKind, out var result)) return result.Kind == DateTimeKind.Local ? result.ToUniversalTime() : DateTime.SpecifyKind(result, DateTimeKind.Utc);
        return DateTime.UtcNow;
    }

    private static string FormatTimestamp(string value) => ParseUtc(value).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
    private static string FormatDuration(TimeSpan duration) => duration.TotalDays >= 1 ? $"{(int)duration.TotalDays}d {duration.Hours:D2}:{duration.Minutes:D2}" : $"{(int)duration.TotalHours:D2}:{duration.Minutes:D2}:{duration.Seconds:D2}";
    private static string FormatBytes(long bytes) { if(bytes<0) bytes=0; string[] units={"B","KB","MB","GB","TB"}; double n=bytes; int i=0; while(n>=1024 && i<units.Length-1){n/=1024;i++;} return $"{n:0.##} {units[i]}"; }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _dbPath, Pooling = _pooling }.ToString());
        connection.Open();
        return connection;
    }
}
