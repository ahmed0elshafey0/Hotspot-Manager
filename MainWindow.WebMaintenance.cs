using System.Globalization;
using HotspotManager.Services;

namespace HotspotManager;

internal sealed record MaintenanceScope(string Kind, string? Target = null, DateOnly? From = null,
    DateOnly? To = null, int? Days = null);

public partial class MainWindow
{
    private sealed record MaintenanceReview(Guid Ticket, Guid Session, long Until, DateTime Today,
        MaintenanceScope Scope, int Retention, string[] Devices, string Revision,
        KeyValuePair<string,(decimal Value,string Unit)>[] Limits, DatabaseService.HistoryPart[] Rows);
    private MaintenanceReview? _review;
    private bool _applyingRetention;
    private readonly System.Windows.Threading.DispatcherTimer _reviewTimer = new() { Interval=TimeSpan.FromMinutes(5) };

    private void ClearReview(object? sender=null, EventArgs? args=null)
    {
        _reviewTimer.Stop();
        _reviewTimer.Tick -= ClearReview;
        _review=null;
    }

    internal async Task<object> ReviewMaintenance(DeviceTransfer request, Action validate)
    {
        validate();
        var apply=request.Operation=="maintain";
        var prior=_review;
        var today=DateTime.Today;
        if (apply && (prior==null || prior.Session!=request.Session || prior.Ticket!=request.Ticket ||
            prior.Until<=Environment.TickCount64 || prior.Today!=today)) throw new DashboardConflictException();
        ClearReview();
        var scope=(apply ? prior!.Scope : request.Scope) ?? throw new ArgumentException();
        bool removal=scope.Kind=="remove";
        bool history=scope.Kind is "range" or "visits" or "retention";
        var retention=_engineSettings.RetentionDays;
        var revision=DashboardPolicyEdit.Version(_quotaState.Policies);
        string[] devices=[];
        KeyValuePair<string,(decimal Value,string Unit)>[] limits=[];
        DatabaseService.HistoryPart[] rows=[];
        string? mac=null;
        var start=DateTime.UnixEpoch;
        var until=today.AddDays(1);
        if (history)
        {
            if (scope.Kind=="retention")
            {
                if (scope.Days is not (>=0 and <=3650)) throw new ArgumentException();
                if (KeepDays.Text.Trim()!=retention.ToString(CultureInfo.InvariantCulture) ||
                    apply && prior!.Retention!=retention) throw new DashboardConflictException();
                until=today.AddDays(-scope.Days.Value);
            }
            else
            {
                if (scope.Target!="all")
                {
                    mac=scope.Target;
                    if (string.IsNullOrWhiteSpace(mac) || !IsValidUnicastMac(mac)) throw new ArgumentException();
                }
                if (scope.Kind=="range")
                {
                    if (scope.From is not { Year: >=2000 } first || scope.To is not { Year: <=2200 } last ||
                        last<first || last.DayNumber-first.DayNumber>366) throw new ArgumentException();
                    start=first.ToDateTime(TimeOnly.MinValue);
                    until=last.AddDays(1).ToDateTime(TimeOnly.MinValue);
                }
                else until=new DateTime(9999,12,30);
            }
            if (!apply && !(scope.Kind=="retention" && scope.Days==0))
            {
                FlushReportUsageBuffer();
                rows=await Task.Run(()=>_database.ReviewHistory(start,until,mac,scope.Kind=="visits"));
            }
        }
        else
        {
            if (scope.Kind is not ("month" or "totals" or "limits" or "remove")) throw new ArgumentException();
            if (GroupHost.Content is GroupsEditor || _editingMac is string editing && HasDesktopDraft(editing,"quota"))
                throw new DashboardConflictException();
            devices=_database.GetDevices().Select(d=>d.MacAddress).Order(StringComparer.Ordinal).ToArray();
            if (removal)
            {
                if (_restoringRoute || _startingRoute || WaitingForSavedRoute || _routeGate.CurrentCount==0 ||
                    _ethernetSharingActive || _managedHotspot!=null || _trafficMonitor?.IsRunning==true || IsWifiHotspotActive())
                    throw new SharingBusyException();
                if (scope.Target!="all" && !devices.Contains(scope.Target)) throw new DashboardConflictException();
                var selected=_allDevices.Where(d=>scope.Target=="all" || d.MacAddress==scope.Target)
                    .OrderBy(d=>d.MacAddress,StringComparer.Ordinal).ToArray();
                if (selected.Length!=(scope.Target=="all"?devices.Length:1) ||
                    selected.Any(d=>HasDesktopDraft(d.MacAddress,"rename")||HasDesktopDraft(d.MacAddress,"limits")))
                    throw new DashboardConflictException();
                revision+=string.Join("/",selected.Select(d=>DeviceToken(d)));
            }
            if (scope.Kind=="limits") limits=MissingLimits();
            if (apply && (!devices.SequenceEqual(prior!.Devices) || !limits.SequenceEqual(prior.Limits) ||
                revision!=prior.Revision)) throw new DashboardConflictException();
        }
        validate();
        if (_exiting || _webBusy || today!=DateTime.Today) throw new DashboardConflictException();
        if (!apply)
        {
            var ticket=Guid.NewGuid();
            _reviewTimer.Tick += ClearReview;
            _reviewTimer.Start();
            _review=new(ticket,request.Session,Environment.TickCount64+300000,today,scope,retention,devices,revision,limits,rows);
            return new { ticket, count=history ? rows.Sum(p=>p.Count) : scope.Kind=="limits" ? limits.Length : removal && scope.Target!="all" ? 1 : devices.Length,
                limits=limits.Select(p=>new {mac=p.Key,p.Value.Value,p.Value.Unit}).ToArray(),
                month=today.ToString("yyyy-MM",CultureInfo.InvariantCulture), usage=FormatUsage(_quotaState.MonthlyUsedBytes) };
        }
        switch (scope.Kind)
        {
            case "remove":
                if (scope.Target=="all") RemoveAllSavedDevices(0);
                else RemoveSavedDevice(_allDevices.Single(d=>d.MacAddress==scope.Target),false);
                ClearImport();
                UpdateHomeDashboard();
                break;
            case "month":
                ResetMonthlyUsage();
                break;
            case "totals":
                ResetDeviceTotals();
                break;
            case "limits":
                EnsureCurrentMonthUsage();
                EnsureDeviceQuotaPeriods();
                RestoreMissingLimits(limits);
                SaveQuotaState(true);
                SyncMonitorClientsAndPolicies();
                UpdateDeviceRowsFromEngine();
                break;
            default:
                if (scope.Kind=="retention")
                {
                    if (_applyingRetention) throw new DashboardConflictException();
                    if (scope.Days==0) { SaveRetention(0); break; }
                    // A stale or cancelled cleanup must not arm deletion on the next launch.
                    _applyingRetention=true;
                    KeepDays.IsEnabled=false;
                    try
                    {
                        SaveRetention(scope.Days!.Value);
                        try
                        {
                            await Task.Run(()=>_database.ReviewHistory(start,until,null,false,
                                delete:true,expected:prior!.Rows,validate:validate));
                        }
                        catch { SaveRetention(retention); throw; }
                    }
                    finally { KeepDays.IsEnabled=true; _applyingRetention=false; }
                }
                else await Task.Run(()=>_database.ReviewHistory(start,until,mac,scope.Kind=="visits",
                    backup:scope.Kind=="range",delete:true,expected:prior!.Rows,validate:validate));
                RefreshReportsData();
                break;
        }
        return new { done=true };
    }
}
