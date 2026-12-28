using System.Globalization;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using HotspotManager.Engine;
using HotspotManager.Services;
using CheckBox = System.Windows.Controls.CheckBox;

namespace HotspotManager;

public partial class MainWindow
{
    private sealed record ClientChoice(string Mac, string Label);
    private sealed record PolicyRow(Guid Id, string Domain, string Details);
    private Guid? _editingRule;
    private int _policyMinute = -1;
    private Dictionary<string,IPAddress[]> _siteAddresses = new();
    private int _policyVersion;
    private static string T(string en,string ar) => UiLanguage.Current.Arabic ? ar : en;
    private static int RuleTab(SiteRule r) => r.Limited ? 3 : r.Days != 0 ? 1 : 2;
    private static Visibility VisibleIf(bool test) => test ? Visibility.Visible : Visibility.Collapsed;
    private bool GlobalWindow(DateTime now)
    {
        var windows = _engineSettings.SiteRules.Where(r => r.Enabled && r.Domain == "*").ToArray();
        return windows.Length == 0 || windows.Any(r => r.Active(now));
    }

    private void PolicyTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PolicyEditor == null || e.Source != PolicyTabs) return;
        var tab = PolicyTabs.SelectedIndex;
        GlobalRules.Visibility = VisibleIf(tab == 0);
        PolicyEditor.Visibility = VisibleIf(tab > 0);
        if (tab <= 0) return;
        ScheduleFields.Visibility = ScheduleGlobal.Visibility = VisibleIf(tab == 1);
        SpeedFields.Visibility = VisibleIf(tab == 3);
        EveryClient.Visibility = VisibleIf(tab != 2);
        NewPolicy(sender,e);
    }

    private void PolicyScopeChanged(object sender, RoutedEventArgs e)
    {
        PolicyDomain.IsEnabled = ScheduleGlobal.IsChecked != true;
        ScopeFields.Visibility = VisibleIf(PolicyDomain.IsEnabled);
        PolicyClients.Visibility = VisibleIf(EveryClient.IsChecked != true);
    }

    private void NewPolicy(object sender, RoutedEventArgs e) => FillPolicy(null);
    private void FillPolicy(SiteRule? rule)
    {
        _editingRule = rule?.Id;
        PolicyNote.Text = "";
        ScheduleGlobal.IsChecked = rule?.Domain == "*";
        PolicyDomain.Text = rule?.Domain is "*" or null ? "" : rule.Domain;
        EveryClient.IsChecked = PolicyTabs.SelectedIndex != 2 && (rule?.Clients.Length ?? 0) == 0;
        PolicyClients.ItemsSource = _allDevices.OrderBy(d => d.IsUnknown).ThenBy(d => d.DeviceType)
            .Select(d => new ClientChoice(d.MacAddress,$"{d.DeviceType}   ·   {d.MacAddress}   ·   {d.IpAddress}")).ToList();
        foreach (ClientChoice item in PolicyClients.Items)
            if (rule?.Clients.Contains(item.Mac) == true) PolicyClients.SelectedItems.Add(item);
        for (int i=0;i<7;i++) ((CheckBox)PolicyDays.Children[i]).IsChecked = ((rule?.Days ?? 127) & (1<<i)) != 0;
        PolicyStart.Text = TimeSpan.FromMinutes(rule?.Start ?? 480).ToString(@"hh\:mm");
        PolicyEnd.Text = TimeSpan.FromMinutes(rule?.End ?? 960).ToString(@"hh\:mm");
        PolicyDown.Text = (rule?.Down ?? 2).ToString(CultureInfo.InvariantCulture);
        PolicyUp.Text = (rule?.Up ?? 0).ToString(CultureInfo.InvariantCulture);
        PolicyScopeChanged(this,new());
        ShowPolicies();
    }

    private void ShowPolicies()
    {
        if (PolicyList == null || PolicyTabs.SelectedIndex < 1) return;
        var now = DateTime.Now;
        PolicyList.ItemsSource = _engineSettings.SiteRules.Where(r => RuleTab(r) == PolicyTabs.SelectedIndex).Select(r =>
        {
            var who = r.Clients.Length == 0 ? T("All devices","كل الأجهزة") :
                string.Join(", ",r.Clients.Select(mac => _allDevices.FirstOrDefault(d => d.MacAddress == mac && !d.IsUnknown)?.DeviceType ?? mac));
            var days = string.Join(" ",Enumerable.Range(0,7).Where(i => (r.Days & 1<<i) != 0).Select(i => UiLanguage.Current["RPDay"+i]));
            var hours = r.Days == 0 ? "" : $" · {days} {r.Start/60:00}:{r.Start%60:00} – {r.End/60:00}:{r.End%60:00}";
            var speed = r.Limited ? $" · ↓ {r.Down} ↑ {r.Up} Mbps" : "";
            var status = !r.Enabled ? T("Disabled","معطّلة") : !_engineSettings.WebsiteFiltersEnabled ? T("Paused","متوقفة") :
                !r.Active(now) ? T("Outside hours","خارج الموعد") : _trafficMonitor?.IsRunning != true ? T("Saved","محفوظة") :
                r.Domain != "*" && (_siteAddresses.GetValueOrDefault(r.Domain)?.Length ?? 0)==0 ? T("Waiting for traffic","بانتظار حركة الشبكة") : T("Active","نشطة");
            return new PolicyRow(r.Id,r.Domain == "*" ? UiLanguage.Current["RPWhole"] : r.Domain,$"{status} · {who}{hours}{speed}");
        }).ToList();
    }

    private SiteRule SelectedRule(object sender) => _engineSettings.SiteRules.Single(r => r.Id == ((PolicyRow)((FrameworkElement)sender).DataContext).Id);
    private void EditPolicy(object sender, RoutedEventArgs e) => FillPolicy(SelectedRule(sender));
    private void TogglePolicy(object sender, RoutedEventArgs e)
    {
        var r = SelectedRule(sender);
        StorePolicy(r with { Enabled = !r.Enabled });
    }
    private void RemovePolicy(object sender, RoutedEventArgs e)
    {
        _engineSettings.SiteRules.Remove(SelectedRule(sender));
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
            var domain = ScheduleGlobal.IsChecked == true ? "*" : NormalizeWebsiteDomain(PolicyDomain.Text);
            var clients = EveryClient.IsChecked == true || domain == "*" ? Array.Empty<string>() :
                PolicyClients.SelectedItems.Cast<ClientChoice>().Select(c => c.Mac).ToArray();
            if (domain != "*" && EveryClient.IsChecked != true && clients.Length == 0)
                throw new ArgumentException(T("Select at least one device.","اختَر جهازًا واحدًا على الأقل."));
            int days = 0, start = 0, end = 0;
            decimal down = 0, up = 0;
            if (tab == 1)
            {
                for (int i=0;i<7;i++) if (((CheckBox)PolicyDays.Children[i]).IsChecked == true) days |= 1<<i;
                if (days == 0 || !TimeOnly.TryParseExact(PolicyStart.Text.Trim(),"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var a)
                    || !TimeOnly.TryParseExact(PolicyEnd.Text.Trim(),"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var b) || a==b)
                    throw new ArgumentException(T("Choose days and distinct HH:mm times.","حدّد أيامًا ووقتين مختلفين بصيغة 08:00."));
                start = a.Hour * 60 + a.Minute;
                end = b.Hour * 60 + b.Minute;
            }
            if (tab == 3 && (!NetworkPolicy.TryRate(PolicyDown.Text,out down) || !NetworkPolicy.TryRate(PolicyUp.Text,out up) || down+up == 0))
                throw new ArgumentException(T("Use 0.01–10000 Mbps in at least one direction.","أدخل سرعة من 0.01 إلى 10000 في اتجاه واحد على الأقل."));
            var old = _engineSettings.SiteRules.FirstOrDefault(r => r.Id == _editingRule);
            StorePolicy(new(old?.Id ?? Guid.NewGuid(),domain,clients,days,start,end,(double)down,(double)up,old?.Enabled ?? true));
            PolicyNote.Text = domain != "*" && _databaseReady && _database.GetWebsiteBlockRules().Any(r => r.IsEnabled && r.Domain == domain)
                ? T("Saved. Disable the full block for this site to narrow its scope.","تم الحفظ. عطّل الحظر الكلي لهذا الموقع لتخصيص النطاق.")
                : T("Saved","تم الحفظ");
        }
        catch (ArgumentException ex) { PolicyNote.Text = ex.Message; }
    }

    private void TickPolicies()
    {
        if (_engineSettings.SiteRules.Count == 0)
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
        PolicyHealth.Text = _trafficMonitor?.EnforcementError ??
            T("Full blocks take priority. A schedule for the full list controls its enabled domains only.",
              "الحظر الكلي له الأولوية. جدول القائمة الكاملة يتحكم في نطاقاتها المفعلة فقط.");
    }

    private async Task RefreshPoliciesAsync(bool enabled, CancellationToken token)
    {
        int version = ++_policyVersion;
        var now = DateTime.Now;
        var active = _engineSettings.SiteRules.Where(r => enabled && r.Domain != "*" && r.Active(now)).ToArray();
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
