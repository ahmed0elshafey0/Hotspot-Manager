using System.Windows;
using HotspotManager.Engine;
using HotspotManager.Services;
using Windows.Networking.Connectivity;

namespace HotspotManager;

public partial class MainWindow
{
    private MonitorWindow? _monitorWindow;
    private string[] _conflicts=[];
    private void OpenMonitor(object sender,RoutedEventArgs e)
    {
        if (_monitorWindow!=null) { _monitorWindow.Activate();return; }
        var monitor=new MonitorWindow(ReadMeter,()=>_databaseReady?_database.GetEventReports(300):[],RecordHealth,ReadLogicalNetwork)
            { Owner=this };
        _monitorWindow=monitor;
        monitor.Closed+=(_,_)=>_monitorWindow=null;
        monitor.Show();
    }

    private LogicalNetwork ReadLogicalNetwork()
    {
        var source=FindAdapterById(_ethernetSharingActive?_icsSourceAdapterId:_selectedAdapter?.Id);
        var target=_ethernetSharingActive?FindAdapterById(_icsTargetAdapterId):null;
        var output=target?.TargetLabel??(_managedHotspot!=null?T("Mobile hotspot","نقطة اتصال"):"—");
        var policies=_quotaState.Policies;
        var clients=_allDevices.Select(d=>{
            var group=policies.For(d.MacAddress);
            var profile=policies.Profiles.Find(p=>p.Id==group?.ProfileId);
            return new MapClient(d.DeviceType,d.MacAddress,d.IpAddress,d.IsOnline,d.SpeedText,d.MonthlyUsageText,d.QuotaText,
                group?.Name??"—",profile?.Name??"—",d.InternetEnabled && !d.QuotaExceeded);
        }).ToArray();
        return new(source?.Name??"—",source?.DefaultGatewayIPv4,output,_routeObserved,clients);
    }

    private void RecordHealth(string type,string message)
    {
        if (!_databaseReady || _exiting) return;
        try { _database.RecordEvent(null,type,message); }
        catch (Microsoft.Data.Sqlite.SqliteException ex) { ManagementStatusText.Message=ex.Message; }
    }

    private MeterReading ReadMeter()
    {
        bool? internet=null;
        try { internet=NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel()==NetworkConnectivityLevel.InternetAccess; }
        catch { }
        var meter=_trafficMonitor;
        var live=meter?.IsRunning==true;
        var clients=_allDevices.Where(d=>d.IsOnline).ToArray();
        var snapshots=live?_trafficEngine.Devices.ToArray():[];
        var source=FindAdapterById(_ethernetSharingActive?_icsSourceAdapterId:_selectedAdapter?.Id);
        return new(_routeObserved,live && meter?.FailureMessage==null && meter?.EnforcementError==null,
            internet,source?.Id,_ethernetSharingActive?_icsTargetAdapterId:null,source?.Name??"—",
            snapshots.Sum(d=>d.DownloadKbps)/1000d,snapshots.Sum(d=>d.UploadKbps)/1000d,clients.Length,
            _allDevices.OrderByDescending(d=>d.MonthlyBytes).Take(8).Select(d=>(d.DeviceType,d.MonthlyBytes)).ToArray(),
            _conflicts,live?meter!.LanMbps:0,FormatUsage(meter?.LanBytes??0));
    }

    private void CheckAddressConflicts(IEnumerable<DiscoveredClient> clients)
    {
        var now=NetworkHealth.Conflicts(clients.SelectMany(c=>c.IpAddresses.Select(ip=>(c.MacAddress,ip))));
        if(now.SequenceEqual(_conflicts))return;
        _conflicts=now;
        if(now.Length==0)return;
        var message=T("Multiple devices report the same IP. Check static addresses and DHCP. ",
            "عدة أجهزة تستخدم العنوان نفسه. راجع العناوين الثابتة وDHCP. ")+string.Join(", ",now);
        RecordHealth("IP_CONFLICT",message);
        ShowNotification(NotificationKind.Background,"RoutePilot",message);
    }
}
