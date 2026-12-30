using System.IO;
using System.Text.Json;
using System.Windows;
using HotspotManager.Engine;
using HotspotManager.Models;
using HotspotManager.Services;

namespace HotspotManager;

public partial class MainWindow
{
    internal sealed record DeviceBackup(int Version, DateTime Day, BackupEntry[] Devices)
    {
        public string? SessionKey { get; init; }
    }
    internal sealed record BackupEntry(string Mac, string Alias, string Name, string Ip, string First, string Last,
        int Connections, bool Allowed, double DownloadMbps, double UploadMbps, decimal Quota, string Unit,
        string Period, long Used, long Daily, long Weekly, long Monthly, long Received, long Sent);

    internal DeviceBackup CreateDeviceBackup()
    {
        EnsureDeviceQuotaPeriods();
        var q = _quotaState;
        return new(1, q.Calendar.Day, _database.GetDevices().Select(d =>
        {
            var mac = d.MacAddress;
            var snap = _trafficEngine.GetDevice(mac);
            return new BackupEntry(mac, d.UserAlias, d.DetectedName, d.IpAddress, d.FirstSeenUtc, d.LastSeenUtc,
                d.ConnectionCount, snap?.InternetEnabled ?? false, snap?.DownloadLimitMbps ?? 0, snap?.UploadLimitMbps ?? 0,
                q.DeviceQuotas.GetValueOrDefault(mac), q.DeviceQuotaUnits.GetValueOrDefault(mac, "GB"),
                GetDeviceQuotaPeriod(mac), q.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(mac),
                q.Calendar.Daily.GetValueOrDefault(mac), q.Calendar.Weekly.GetValueOrDefault(mac),
                q.Calendar.Monthly.GetValueOrDefault(mac), snap?.LifetimeReceivedBytes ?? 0, snap?.LifetimeSentBytes ?? 0);
        }).ToArray()) { SessionKey = q.HotspotSessionKey };
    }

    internal static DeviceBackup ReadDeviceBackup(string json)
    {
        using var document = JsonDocument.Parse(json);
        var fields = typeof(BackupEntry).GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        static bool Complete(JsonElement obj, HashSet<string> required)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            return obj.EnumerateObject().All(p => keys.Add(p.Name)) && required.IsSubsetOf(keys);
        }
        if (!Complete(document.RootElement, ["Version","Day","Devices"]) ||
            document.RootElement.GetProperty("Devices").GetArrayLength() is < 1 or > 10000 ||
            !document.RootElement.GetProperty("Devices").EnumerateArray().All(d => Complete(d, fields)))
            throw new InvalidDataException("Incomplete or ambiguous device backup.");
        var backup = document.Deserialize<DeviceBackup>();
        if (backup is not { Version: 1, Devices.Length: > 0 and <= 10000 } || backup.Day == default)
            throw new InvalidDataException("Select a non-empty RoutePilot device backup (version 1).");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in backup.Devices)
        {
            if (d == null || d.Mac == null || !IsValidUnicastMac(d.Mac) || !seen.Add(d.Mac) ||
                d.Mac.Split(':').Any(part => !part.All(Uri.IsHexDigit)) ||
                new[] { d.Alias, d.Name, d.Ip, d.First, d.Last }.Any(s => s == null || s.Length > 512) ||
                d.Connections < 0 || d.DownloadMbps is < 0 or > 10000 || d.UploadMbps is < 0 or > 10000 ||
                d.Unit is not ("GB" or "MB") || d.Period is not ("Session" or "Daily" or "Weekly" or "Monthly") ||
                d.Quota < 0 || d.Quota > long.MaxValue / QuotaToBytes(1, d.Unit) ||
                new[] { d.Used, d.Daily, d.Weekly, d.Monthly, d.Received, d.Sent }.Any(n => n < 0))
                throw new InvalidDataException("Invalid or duplicate device, quota, or bandwidth value.");
        }
        return backup;
    }

    private void ExportDevices_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Device backup (*.json)|*.json",
            FileName = $"Hotspot-Devices-{DateTime.Now:yyyy-MM-dd}.json", DefaultExt = ".json" };
        if (!_databaseReady || dialog.ShowDialog(this) != true) return;
        try
        {
            var backup = CreateDeviceBackup();
            if (backup.Devices.Length == 0) throw new InvalidDataException("No saved devices to export.");
            var temp = dialog.FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(backup, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temp, dialog.FileName, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            ManagementStatusText.Message = $"Exported {backup.Devices.Length} devices.";
        }
        catch (Exception ex) { ThemedMessageDialog.Show(ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private void ImportDevices_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Device backup (*.json)|*.json" };
        if (!_databaseReady || dialog.ShowDialog(this) != true) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > 16 * 1024 * 1024) throw new InvalidDataException("Backup exceeds 16 MB.");
            var backup = ReadDeviceBackup(File.ReadAllText(dialog.FileName));
            var current = _database.GetDevices().Select(d => d.MacAddress).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var matches = backup.Devices.Count(d => current.Contains(d.Mac));
            if (ThemedMessageDialog.Show($"Import {backup.Devices.Length} devices? This replaces settings and usage for {matches} matching MAC addresses and leaves other devices unchanged. The backup grants Internet access to {backup.Devices.Count(d => d.Allowed)} devices. Only import a trusted file.",
                "Import devices", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            RestoreDeviceBackup(backup);
            LoadManagementDeviceRows(new List<DiscoveredClient>());
            UpdateHomeDashboard();
            ManagementStatusText.Message = $"Imported {backup.Devices.Length} devices.";
        }
        catch (Exception ex) { ThemedMessageDialog.Show(ex.Message, "Import failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    internal void RestoreDeviceBackup(DeviceBackup backup, Dictionary<string,bool>? rules = null, decimal? totalGb = null, GroupPolicies? groups = null, bool includeSettings = false, Action? validate = null)
    {
        if (_exiting || _routeGate.CurrentCount == 0 || _ethernetSharingActive || _trafficMonitor?.IsRunning == true || IsWifiHotspotActive())
            throw new InvalidOperationException("Stop sharing before importing device settings.");
        EnsureCurrentMonthUsage();
        EnsureDeviceQuotaPeriods();
        var previous = _quotaState;
        var q = JsonSerializer.Deserialize<QuotaState>(JsonSerializer.Serialize(previous))!;
        var now = DateTime.Now;
        q.TotalQuotaGb = totalGb ?? q.TotalQuotaGb;
        if (groups!=null) { q.Policies=groups; q.Policies.Accrue(now,[]); }
        q.TotalUsedBytes = previous.TotalUsedBytes;
        q.Calendar.Advance(now);
        var unattributed = Math.Max(0, q.MonthlyUsedBytes - MonthlySum(q.Calendar));
        var rows = new List<DeviceRow>();
        var snapshots = new List<DeviceTrafficSnapshot>();
        foreach (var d in backup.Devices)
        {
            var mac = d.Mac.ToUpperInvariant();
            rows.Add(new DeviceRow { MacAddress = mac, UserAlias = d.Alias, DetectedName = d.Name, IpAddress = d.Ip,
                ConnectionCount = d.Connections, FirstSeenUtc = d.First, LastSeenUtc = d.Last });
            q.Calendar.Daily[mac] = now.Date == backup.Day.Date ? d.Daily : 0;
            q.Calendar.Weekly[mac] = DeviceCalendarUsage.Monday(now) == DeviceCalendarUsage.Monday(backup.Day) ? d.Weekly : 0;
            q.Calendar.Monthly[mac] = DeviceCalendarUsage.MonthStart(now) == DeviceCalendarUsage.MonthStart(backup.Day) ? d.Monthly : 0;
            var key = GetQuotaPeriodKey(d.Period, now);
            var samePeriod = d.Period == "Session" ? !string.IsNullOrEmpty(key) && key == backup.SessionKey
                : key == GetQuotaPeriodKey(d.Period, backup.Day);
            var used = samePeriod ? d.Used : 0;
            if (d.Quota > 0) q.DeviceQuotas[mac] = d.Quota;
            else q.DeviceQuotas.Remove(mac);
            q.DeviceQuotaPeriods[mac] = d.Period;
            q.DeviceQuotaUnits[mac] = d.Unit;
            q.DeviceQuotaPeriodKeys[mac] = key;
            q.DeviceQuotaPeriodUsedBytes[mac] = used;
            q.DeviceQuotaWarningsShown.Remove(mac);
            snapshots.Add(new DeviceTrafficSnapshot { DeviceKey = mac, InternetEnabled = d.Allowed,
                DownloadLimitMbps = d.DownloadMbps, UploadLimitMbps = d.UploadMbps, LifetimeReceivedBytes = d.Received,
                LifetimeSentBytes = d.Sent, QuotaEnabled = d.Quota > 0, QuotaBytes = (long)QuotaToBytes(d.Quota, d.Unit),
                QuotaUsedBytes = used, QuotaUsageInitialized = true });
        }
        // Calendar-month counters cannot reconstruct a custom billing cycle or a
        // separately reset group. Replace only contributions tracking the full month.
        if (groups==null)
        {
            var imported=snapshots.Select(d=>d.DeviceKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var month=DeviceCalendarUsage.MonthStart(now);
            for(int i=0;i<q.Policies.Groups.Count;i++)
            {
                var group=q.Policies.Groups[i];
                if (group.RenewalDay!=1 || group.Cycle!=month || group.Contributions==null) continue;
                foreach(var member in group.Members)
                {
                    var mac=member.ToUpperInvariant();
                    if (imported.Contains(mac) && group.Contributions.TryGetValue(mac,out var prior) &&
                        prior==previous.Calendar.Monthly.GetValueOrDefault(mac))
                        group.Contributions[mac]=q.Calendar.Monthly.GetValueOrDefault(mac);
                }
                var total=group.Contributions.Values.Aggregate(0L,SaturatingAdd);
                q.Policies.Groups[i]=group with {Used=total};
            }
        }
        q.MonthlyUsedBytes = SaturatingAdd(unattributed, MonthlySum(q.Calendar));
        FlushReportUsageBuffer();
        MeterCheckpoint.Recover(MeterFolder);
        validate?.Invoke();
        var importId = _database.BeginDeviceImport(includeSettings);
        try
        {
            _trafficEngine.MergeSnapshots(snapshots, save => _database.MergeDeviceRecords(rows, () =>
            {
                validate?.Invoke();
                if (includeSettings) WriteSettings();
                _quotaState = q;
                SaveQuotaState(true);
                save();
            }, importId, rules));
        }
        catch
        {
            _quotaState = previous;
            throw;
        }
        finally
        {
            try { _database.RecoverDeviceImport(); }
            catch (Exception ex)
            {
                // Do not accept further policy edits over an unresolved import.
                _exiting = true;
                System.Windows.Application.Current.Shutdown(1);
                throw new IOException(T("Check storage and restart RoutePilot to recover the device import.",
                    "راجع التخزين وأعد تشغيل البرنامج لاستعادة بيانات الأجهزة."), ex);
            }
        }
        if (AllDevicesGrid.SelectedItem is DeviceRow selected &&
            snapshots.Any(d=>d.DeviceKey.Equals(selected.MacAddress,StringComparison.OrdinalIgnoreCase)))
        {
            LoadQuotaEditor(selected);
            LoadSpeedEditor(_trafficEngine.GetDevice(selected.MacAddress));
        }
        UpdateMonthlyUsageFooter();
    }
}
