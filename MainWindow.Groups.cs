using System.Text.Json;
using System.Windows;
using HotspotManager.Engine;

namespace HotspotManager;

public partial class MainWindow
{
    private GroupsEditor CreateGroupEditor() => new(()=>_quotaState.Policies,()=>_allDevices,CommitGroupPolicy);

    private GroupsEditor? _groupDraft;

    private void ShowGroupEditor(bool visible)
    {
        // Detach the view so its dispatcher timer stops and dashboard edits remain possible.
        if (!visible)
        {
            if (GroupHost.Content is GroupsEditor active)
                _groupDraft = active.SuspendDraft() ? active : null;
            GroupHost.Content = null;
            return;
        }
        if (GroupHost.Content is GroupsEditor) return;
        var editor = _groupDraft ?? CreateGroupEditor();
        _groupDraft = null;
        editor.ResumeDraft();
        GroupHost.Content = editor;
    }

    private void ReconcileGroups(GroupPolicies policies, DateTime? localTime = null)
    {
        var now = localTime ?? DateTime.Now;
        var history=new Dictionary<DateTime,IReadOnlyDictionary<string,long>>();
        policies.Reconcile(start=>{
            if(start==DeviceCalendarUsage.MonthStart(now)) return _quotaState.Calendar.Monthly;
            if(!history.TryGetValue(start,out var totals))
            {
                if(!_databaseReady) throw new InvalidOperationException(T("Usage history unavailable.","سجل الاستهلاك غير متاح."));
                var until = now.AddTicks(1);
                var data=_database.GetDeviceTotalsSince(start,until);
                var fromUtc = start.ToUniversalTime();
                var untilUtc = until.ToUniversalTime();
                foreach(var (key,value) in _reportUsageBuffer)
                    if(value.SampleUtc >= fromUtc && value.SampleUtc < untilUtc)
                        data[key.Item1]=SaturatingAdd(data.GetValueOrDefault(key.Item1),SaturatingAdd(value.Download,value.Upload));
                history[start]=totals=data;
            }
            return totals;
        });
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
        ReconcileGroups(draft);
        _quotaState.Policies=draft;
        try { SaveQuotaState(true); }
        catch { _quotaState.Policies=old;throw; }
        SyncMonitorClientsAndPolicies();
        UpdateDeviceRowsFromEngine();
    }
}
