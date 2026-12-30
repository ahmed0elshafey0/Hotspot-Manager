using System.Globalization;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using HotspotManager.Engine;
using HotspotManager.Services;
using HotspotManager.Models;
using CheckBox = System.Windows.Controls.CheckBox;

namespace HotspotManager;

public partial class MainWindow
{
    private sealed class ClientChoice(DeviceRow device)
    {
        public DeviceRow Device { get; } = device;
        public bool Chosen { get; set; }
    }
    private List<ClientChoice> _scheduleClients = [];
    private sealed record PolicyRow(Guid Id, string Domain, string Details, string Status, string FullBlock, bool Blocking, bool Inactive, string ToggleLabel, bool FullDisabled);
    private sealed record GroupRow(string Mac, string Name, string Ip, int Count, bool Enabled);
    private string? _policyMac;
    private Guid? _editingRule;
    private int _policyMinute = -1;
    private Dictionary<string,IPAddress[]> _siteAddresses = new();
    private int _policyVersion;
    private static string T(string en,string ar) => UiLanguage.Current.Arabic ? ar : en;
    private static int RuleTab(SiteRule r) => r.Limited ? -1 : r.Days != 0 ? 1 : 2;
    private static Visibility VisibleIf(bool test) => test ? Visibility.Visible : Visibility.Collapsed;
    private void PolicyTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PolicyEditor == null || e.Source != PolicyTabs) return;
        _policyMac = null;
        OpenPolicyPage();
    }

    private void OpenPolicyPage()
    {
        var tab = PolicyTabs.SelectedIndex;
        bool groups = tab == 2 && _policyMac == null;
        GlobalRules.Visibility = VisibleIf(tab == 0);
        DeviceGroups.Visibility = VisibleIf(groups);
        PolicyEditor.Visibility = VisibleIf(tab > 0 && !groups);
        DeviceRuleHeading.Visibility = VisibleIf(tab == 2 && !groups);
        ScheduleFields.Visibility = VisibleIf(tab == 1);
        PolicyEditor.ScrollToTop();
        RuleDetailsColumn.Visibility = VisibleIf(tab == 1);
        _layouts.GetValueOrDefault(PolicyList)?.QueueFit();
        ScopeFields.Visibility = VisibleIf(tab != 2);
        if (tab > 0) FillPolicy(null);
    }

    private void PolicyScopeChanged(object sender, RoutedEventArgs e) =>
        SchedulePicker.Visibility = VisibleIf(EveryClient.IsChecked != true);

    private string _deviceQuery = "";
    private void DevicePickerSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not System.Windows.Controls.TextBox input || input.TemplatedParent != DevicePicker ||
            DevicePicker?.SelectedItem != null || DevicePicker?.ItemsSource is not System.Windows.Data.ListCollectionView view) return;
        _deviceQuery = input.Text.Trim();
        view.Refresh();
        if (DevicePicker.IsKeyboardFocusWithin && _deviceQuery.Length > 0) DevicePicker.IsDropDownOpen = true;
    }

    private void FilterDeviceGroups(object sender, TextChangedEventArgs e)
    {
        if (DeviceGroupList != null) ShowPolicies();
    }

    private void FilterScheduleClients(object sender, TextChangedEventArgs e)
    {
        if (PolicyClients == null) return;
        string term = ScheduleSearch.Text.Trim();
        PolicyClients.ItemsSource = _scheduleClients.Where(c => c.Device.MatchesSearch(term)).ToList();
    }

    private void SelectAllDays(object sender, RoutedEventArgs e)
    {
        foreach (var day in PolicyDays.Children.OfType<CheckBox>()) day.IsChecked = AllDays.IsChecked;
    }

    private void SyncDays(object sender, RoutedEventArgs e) =>
        AllDays.IsChecked = PolicyDays.Children.OfType<CheckBox>().All(day => day.IsChecked == true);

    private void AddDeviceGroup(object sender, SelectionChangedEventArgs e)
    {
        if (DevicePicker.SelectedItem is not DeviceRow device) return;
        _engineSettings.DeviceBlockGroups.TryAdd(device.MacAddress, true);
        DevicePicker.SelectedIndex = -1;
        DevicePicker.Text = "";
        AddDeviceTool.SetOpen(false);
        _deviceQuery = "";
        if (DevicePicker.ItemsSource is System.Windows.Data.ListCollectionView view) view.Refresh();
        SaveEngineSettings();
        ShowPolicies();
    }

    private void EditGroup(object sender, RoutedEventArgs e)
    {
        _policyMac = ((GroupRow)((FrameworkElement)sender).DataContext).Mac;
        OpenPolicyPage();
    }

    private void BackToGroups(object sender, RoutedEventArgs e)
    {
        _policyMac = null;
        OpenPolicyPage();
    }

    private void ToggleGroup(object sender, RoutedEventArgs e)
    {
        var group = (GroupRow)((FrameworkElement)sender).DataContext;
        _engineSettings.DeviceBlockGroups[group.Mac] = !group.Enabled;
        PoliciesChanged();
    }

    private void NewPolicy(object sender, RoutedEventArgs e) => FillPolicy(null);
    private void FillPolicy(SiteRule? rule)
    {
        _editingRule = rule?.Id;
        PolicyNote.Text = "";
        PolicyDomain.Text = rule?.Domain ?? "";
        EveryClient.IsChecked = PolicyTabs.SelectedIndex != 2 && (rule?.Clients.Length ?? 0) == 0;
        ScheduleSearch.Clear();
        _scheduleClients = _allDevices.OrderBy(d => d.IsUnknown).ThenBy(d => d.DeviceType).ThenBy(d => d.MacAddress)
            .Select(d => new ClientChoice(d) { Chosen = rule?.AppliesTo(d.MacAddress) == true && rule.Clients.Length > 0 }).ToList();
        PolicyClients.ItemsSource = _scheduleClients;
        AllDays.IsChecked = (rule?.Days ?? 127) == 127;
        for (int i=0;i<7;i++) ((CheckBox)PolicyDays.Children[i]).IsChecked = ((rule?.Days ?? 127) & (1<<i)) != 0;
        PolicyStart.Text = TimeSpan.FromMinutes(rule?.Start ?? 480).ToString(@"hh\:mm");
        PolicyEnd.Text = TimeSpan.FromMinutes(rule?.End ?? 960).ToString(@"hh\:mm");
        PolicyScopeChanged(this,new());
        ShowPolicies();
    }

    private void ShowPolicies()
    {
        if (PolicyList == null || PolicyTabs.SelectedIndex < 1) return;
        var now = DateTime.Now;
        var tab = PolicyTabs.SelectedIndex;
        if (tab == 2)
        {
            if (_policyMac == null)
            {
                var filter = GroupSearch.Text.Trim();
                var deviceRules = _engineSettings.SiteRules.Where(r => RuleTab(r) == 2).ToArray();
                var groups = _engineSettings.DeviceBlockGroups.Keys.Concat(deviceRules.SelectMany(r => r.Clients))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Select(mac =>
                    {
                        var device = _allDevices.FirstOrDefault(d => d.MacAddress == mac);
                        return new GroupRow(mac, device?.DeviceType ?? "—", device?.IpAddress ?? "—",
                            deviceRules.Count(r => r.AppliesTo(mac)), _engineSettings.DeviceBlocksEnabled(mac));
                    }).Where(g => filter.Length == 0 || g.Mac.Contains(filter,StringComparison.OrdinalIgnoreCase)
                        || g.Name.Contains(filter,StringComparison.OrdinalIgnoreCase) || g.Ip.Contains(filter,StringComparison.OrdinalIgnoreCase))
                    .OrderBy(g => DeviceRow.UnknownName(g.Name)).ThenBy(g => g.Name).ThenBy(g => g.Mac).ToList();
                if (DeviceGroupList.ItemsSource is not List<GroupRow> previous || !previous.SequenceEqual(groups))
                    Controls.TableRows.Replace(DeviceGroupList, groups);
                return;
            }
            var current = _allDevices.FirstOrDefault(d => d.MacAddress == _policyMac);
            DeviceRuleTitle.Text = $"{current?.DeviceType} · {_policyMac}";
        }
        var fullRules = _databaseReady ? _database.GetWebsiteBlockRules() : [];
        Controls.TableRows.Replace(PolicyList, _engineSettings.SiteRules.Where(r => RuleTab(r) == tab && (tab != 2 || r.AppliesTo(_policyMac!))).Select(r =>
        {
            var who = r.Clients.Length == 0 ? T("All devices","كل الأجهزة") :
                string.Join(", ",r.Clients.Select(mac => _allDevices.FirstOrDefault(d => d.MacAddress == mac && !d.IsUnknown)?.DeviceType ?? mac));
            var days = r.Days == 127 ? UiLanguage.Current["RPAllDays"] : string.Join(" ",Enumerable.Range(0,7).Where(i => (r.Days & 1<<i) != 0).Select(i => UiLanguage.Current["RPDay"+i]));
            var hours = r.Days == 0 ? "" : $" · {days} {r.Start/60:00}:{r.Start%60:00} – {r.End/60:00}:{r.End%60:00}";
            var disabled = !r.Enabled || tab == 2 && !_engineSettings.DeviceBlocksEnabled(_policyMac!);
            var inactive = disabled || !_engineSettings.WebsiteFiltersEnabled || !r.Active(now);
            var status = disabled ? T("Disabled","معطّلة") : !_engineSettings.WebsiteFiltersEnabled ? T("Paused","متوقفة") :
                !r.Active(now) ? T("Outside hours","خارج الموعد") :
                T("Blocked","محظور");
            var members = fullRules.Where(f => NetworkPolicy.MatchesSite(f.Domain, r.Domain)).ToArray();
            var membership = members.Length == 0 ? "" : UiLanguage.Current["RPGlobal"];
            bool fullDisabled = members.Length > 0 && !members.Any(f => f.IsEnabled);
            if (fullDisabled) membership += " · " + UiLanguage.Current["RPDisabled"];
            return new PolicyRow(r.Id,r.Domain,$"{who}{hours}",status,
                membership, !inactive, inactive,
                UiLanguage.Display(r.Enabled ? "Disable" : "Enable"), fullDisabled);
        }).ToList());
    }

    private SiteRule SelectedRule(object sender) =>
        _engineSettings.SiteRules.Single(r => r.Id == ((PolicyRow)((FrameworkElement)sender).DataContext).Id);

    private SiteRule DetachDeviceRule(SiteRule rule)
    {
        if (PolicyTabs.SelectedIndex != 2 || _policyMac == null || rule.Clients.Length <= 1) return rule;
        int index = _engineSettings.SiteRules.FindIndex(r => r.Id == rule.Id);
        _engineSettings.SiteRules[index] = rule with { Clients = rule.Clients.Where(mac => mac != _policyMac).ToArray() };
        return rule with { Id = Guid.NewGuid(), Clients = [_policyMac] };
    }
    private void EditPolicy(object sender, RoutedEventArgs e) => FillPolicy(SelectedRule(sender));
    private void TogglePolicy(object sender, RoutedEventArgs e)
    {
        var r = DetachDeviceRule(SelectedRule(sender));
        StorePolicy(r with { Enabled = !r.Enabled });
    }
    private void RemovePolicy(object sender, RoutedEventArgs e)
    {
        _engineSettings.SiteRules.Remove(DetachDeviceRule(SelectedRule(sender)));
        PoliciesChanged();
    }

    private void StorePolicy(SiteRule rule)
    {
        var rules = _engineSettings.SiteRules;
        var index = rules.FindIndex(r => r.Id == rule.Id);
        if (index >= 0) rules[index] = rule;
        else rules.Add(rule);
        PoliciesChanged();
    }

    private void PoliciesChanged()
    {
        SaveEngineSettings();
        FillPolicy(null);
        _ = RefreshWebsiteBlockRulesAsync();
    }

    private void SavePolicy(object sender, RoutedEventArgs e)
    {
        try
        {
            int tab = PolicyTabs.SelectedIndex;
            var domain = NormalizeWebsiteDomain(PolicyDomain.Text);
            string[] clients = tab == 2 && _policyMac != null ? [_policyMac] : EveryClient.IsChecked == true ? [] :
                _scheduleClients.Where(c => c.Chosen).Select(c => c.Device.MacAddress).ToArray();
            if (domain != "*" && EveryClient.IsChecked != true && clients.Length == 0)
                throw new ArgumentException(T("Select at least one device.","اختَر جهازًا واحدًا على الأقل."));
            int days = 0, start = 0, end = 0;
            if (tab == 1)
            {
                for (int i=0;i<7;i++) if (((CheckBox)PolicyDays.Children[i]).IsChecked == true) days |= 1<<i;
                if (days == 0 || !TimeOnly.TryParseExact(PolicyStart.Text.Trim(),"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var a)
                    || !TimeOnly.TryParseExact(PolicyEnd.Text.Trim(),"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var b) || a==b)
                    throw new ArgumentException(T("Choose days and distinct HH:mm times.","حدّد أيامًا ووقتين مختلفين بصيغة 08:00."));
                start = a.Hour * 60 + a.Minute;
                end = b.Hour * 60 + b.Minute;
            }
            var old = _engineSettings.SiteRules.FirstOrDefault(r => r.Id == _editingRule);
            if (tab == 2 && _engineSettings.SiteRules.Any(r => RuleTab(r) == 2 && r.Id != old?.Id && r.Domain == domain && r.AppliesTo(_policyMac!)))
                throw new ArgumentException(T("This device already has a rule for this domain.","توجد قاعدة لهذا النطاق على هذا الجهاز بالفعل."));
            if (old != null) old = DetachDeviceRule(old);
            StorePolicy(new(old?.Id ?? Guid.NewGuid(),domain,clients,days,start,end,0,0,old?.Enabled ?? true));
            PolicyNote.Text = domain != "*" && _databaseReady && _database.GetWebsiteBlockRules().Any(r => r.IsEnabled && NetworkPolicy.MatchesSite(r.Domain, domain))
                ? T("Saved. Disable the full block for this site to narrow its scope.","تم الحفظ. عطّل الحظر الكلي لهذا الموقع لتخصيص النطاق.")
                : T("Saved","تم الحفظ");
        }
        catch (ArgumentException ex) { PolicyNote.Text = ex.Message; }
    }

    private void TickPolicies()
    {
        if (!_engineSettings.SiteRules.Any(r => !r.Limited))
        {
            PolicyHealth.Text = "";
            return;
        }
        var now = DateTime.Now;
        int minute = now.Hour*60+now.Minute+1440*(int)now.DayOfWeek;
        if (minute != _policyMinute)
        {
            _policyMinute = minute;
            _ = RefreshWebsiteBlockRulesAsync();
        }
        PolicyHealth.Text = _trafficMonitor?.EnforcementError ?? "";
    }

    private async Task RefreshPoliciesAsync(SiteRule[] active, CancellationToken token)
    {
        int version = ++_policyVersion;
        var monitor = _trafficMonitor;
        monitor?.Sites.Configure(active,_siteAddresses);
        ShowPolicies();
        if (monitor?.IsRunning != true || active.Length == 0) return;
        try
        {
            var next = new Dictionary<string,IPAddress[]>();
            await Task.WhenAll(active.Select(r => r.Domain).Distinct().Select(async domain =>
            {
                var responses = await Task.WhenAll(NetworkPolicy.Hosts(domain).Select(h => ResolveWebsiteHostAsync(h,token)));
                next[domain] = responses.SelectMany(a => a ?? []).Where(AppDnsTracker.PublicDestination).Distinct().Take(256).ToArray();
            }));
            if (token.IsCancellationRequested || version != _policyVersion || monitor != _trafficMonitor) return;
            _siteAddresses = next;
            monitor.Sites.Configure(active,next);
            ShowPolicies();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { PolicyHealth.Text = ex.Message; }
    }
}
