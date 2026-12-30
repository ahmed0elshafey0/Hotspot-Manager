using System.IO;
using System.Text.Json;
using HotspotManager.Models;
using HotspotManager.Services;

namespace HotspotManager;

internal sealed record DeviceTransfer(string Operation, Guid Session, MainWindow.DeviceBackup? Backup = null,
    Guid Ticket = default, bool RestoreAccess = false, MaintenanceScope? Scope = null);
internal sealed record ImportConfirmation(Guid Ticket, string Current, bool Confirm, bool RestoreAccess);
internal sealed class SharingBusyException : InvalidOperationException;

public partial class MainWindow
{
    // One bounded, short-lived preview on the dispatcher. The browser cannot replace its contents on apply.
    private sealed record PendingImport(Guid Ticket, Guid Session, long Expires, DeviceBackup Backup,
        DeviceBackup Before, string Policies);
    private PendingImport? _pendingImport;
    private readonly System.Windows.Threading.DispatcherTimer _importTimer = new() { Interval = TimeSpan.FromMinutes(5) };

    private void ClearImport(object? sender = null, EventArgs? args = null)
    {
        _importTimer.Stop();
        _importTimer.Tick -= ClearImport;
        _pendingImport = null;
    }

    internal object TransferDevices(DeviceTransfer request, Action validate)
    {
        validate();
        if (!_databaseReady || _exiting || _webBusy) throw new InvalidOperationException();
        if (request.Operation == "export")
        {
            var snapshot = CreateDeviceBackup();
            if (snapshot.Devices.Length == 0) throw new InvalidDataException();
            return snapshot;
        }

        var pending = _pendingImport;
        var preview = request.Operation == "preview";
        if (!preview && (request.Operation != "apply" || pending == null || pending.Ticket != request.Ticket ||
            pending.Session != request.Session || pending.Expires <= Environment.TickCount64))
            throw new DashboardConflictException();
        var backup = preview ? request.Backup! : pending!.Backup;
        ClearImport();
        if (WaitingForSavedRoute || _restoringRoute || _startingRoute || _managedHotspot != null ||
            _ethernetSharingActive || _routeGate.CurrentCount == 0 || _trafficMonitor?.IsRunning == true || IsWifiHotspotActive())
            throw new SharingBusyException();
        if (GroupHost.Content is GroupsEditor || backup.Devices.Any(d =>
            HasDesktopDraft(d.Mac.ToUpperInvariant(), "rename") || HasDesktopDraft(d.Mac.ToUpperInvariant(), "quota") ||
            HasDesktopDraft(d.Mac.ToUpperInvariant(), "limits"))) throw new DashboardConflictException();

        var before = CreateDeviceBackup();
        var existing = before.Devices.ToDictionary(d => d.Mac, StringComparer.OrdinalIgnoreCase);
        var policies = DashboardPolicyEdit.Version(_quotaState.Policies);
        validate();
        if (preview)
        {
            var ticket = Guid.NewGuid();
            _pendingImport = new(ticket, request.Session, Environment.TickCount64 + 300000, backup, before, policies);
            _importTimer.Tick += ClearImport;
            _importTimer.Start();
            return new { ticket, day = backup.Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                devices = backup.Devices.Select(d => new { d.Mac, name = string.IsNullOrEmpty(d.Alias) ? d.Name : d.Alias,
                    matched = existing.ContainsKey(d.Mac), current = existing.GetValueOrDefault(d.Mac)?.Allowed ?? false,
                    d.Allowed, d.Quota, d.Unit, d.Period, d.DownloadMbps, d.UploadMbps }).ToArray() };
        }
        if (before.Day != pending!.Before.Day || before.SessionKey != pending.Before.SessionKey ||
            policies != pending.Policies || existing.Count != pending.Before.Devices.Length ||
            pending.Before.Devices.Any(d => existing.GetValueOrDefault(d.Mac) != d))
            throw new DashboardConflictException();

        if (!request.RestoreAccess)
            backup = backup with { Devices = backup.Devices.Select(d => d with
                { Allowed = existing.GetValueOrDefault(d.Mac)?.Allowed ?? false }).ToArray() };
        RestoreDeviceBackup(backup, validate: validate);
        foreach (var d in backup.Devices) _deviceEdits.Invalidate(d.Mac);
        LoadManagementDeviceRows(new List<DiscoveredClient>());
        UpdateHomeDashboard();
        return new { imported = backup.Devices.Length };
    }
}
