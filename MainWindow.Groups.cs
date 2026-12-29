using System.Text.Json;
using System.Windows;
using HotspotManager.Engine;

namespace HotspotManager;

public partial class MainWindow
{
    private void OpenGroups(object sender,RoutedEventArgs e)
    {
        var editor=new GroupsWindow(()=>_quotaState.Policies,()=>_allDevices,CommitGroupPolicy) { Owner=this };
        editor.ShowDialog();
    }

    private void CommitGroupPolicy(Action<GroupPolicies> edit)
    {
        // Settle pending samples against the old membership before moving clients.
        if (_trafficMonitor?.IsRunning==true) CollectTrafficSamples();
        var old=_quotaState.Policies;
        var draft=JsonSerializer.Deserialize<GroupPolicies>(JsonSerializer.Serialize(old))!;
        draft.Accrue(DateTime.Now,[]);
        edit(draft);
        var known=_allDevices.Select(d=>d.MacAddress).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (draft.Groups.SelectMany(g=>g.Members).Any(mac=>!known.Contains(mac)))
            throw new InvalidOperationException(T("Device list changed. Reopen groups.","تغيرت الأجهزة. أعد فتح المجموعات."));
        _quotaState.Policies=draft;
        try { SaveQuotaState(true); }
        catch { _quotaState.Policies=old;throw; }
        SyncMonitorClientsAndPolicies();
        UpdateDeviceRowsFromEngine();
    }
}
