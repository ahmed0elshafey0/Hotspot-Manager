using System.Net;
using System.Windows;
using HotspotManager.Engine;
using HotspotManager.Models;
using HotspotManager.Services;

namespace HotspotManager;

public partial class MainWindow
{
    private LanDashboard? _web;
    private bool _webBusy;
    private long _retryWeb;

    private void DashboardLoaded(object sender, RoutedEventArgs e)
    {
        WebPort.Text = _engineSettings.WebPort.ToString();
        RefreshWebAddresses();
        WebAddress.DropDownOpened += (_,_) => RefreshWebAddresses();
        RetryWeb();
    }

    private void RefreshWebAddresses()
    {
        var selected = WebAddress.SelectedItem as string ?? _engineSettings.WebAddress;
        var addresses = LanDashboard.Addresses().Select(a => a.Address.ToString()).Distinct().ToList();
        WebAddress.ItemsSource = addresses;
        WebAddress.SelectedItem = addresses.Contains(selected ?? "") ? selected : addresses.FirstOrDefault();
    }

    private void RetryWeb()
    {
        if (_webBusy || _exiting || _engineSettings.WebAddress == null || Environment.TickCount64 < _retryWeb) return;
        _retryWeb = Environment.TickCount64 + 15000;
        if (_web == null || !LanDashboard.Addresses().Any(a => a.Address.ToString() == _engineSettings.WebAddress))
            _ = StartWebAsync();
    }

    private async void EnableWeb(object sender, RoutedEventArgs e)
    {
        if (_webBusy) return;
        if (WebAddress.SelectedItem is not string address || !int.TryParse(WebPort.Text,out int port) ||
            port is < 1024 or > 65535 || WebPassword.Password.Length is < 12 or > 128 || string.IsNullOrWhiteSpace(WebPassword.Password))
        {
            WebStatus.Text = T("Select a LAN IP, port 1024–65535 and a password of 12–128 characters.",
                "اختر عنوانًا محليًا ومنفذًا بين 1024 و65535 وكلمة مرور من 12 إلى 128 حرفًا.");
            return;
        }
        _engineSettings.WebAddress = address;
        _engineSettings.WebPort = port;
        _engineSettings.WebCredential = LanDashboard.CreateCredential(WebPassword.Password);
        WebPassword.Clear();
        SaveEngineSettings();
        await StartWebAsync();
    }

    private async void DisableWeb(object sender, RoutedEventArgs e)
    {
        if (_webBusy) return;
        _engineSettings.WebAddress = _engineSettings.WebCredential = null;
        SaveEngineSettings();
        await StartWebAsync();
    }

    private async Task StartWebAsync()
    {
        _webBusy = true;
        try
        {
            var previous = _web;
            _web = null;
            if (previous != null) await previous.DisposeAsync();
            WebStatus.Text = T("Web dashboard off","لوحة الويب متوقفة");
            if (_engineSettings.WebAddress == null || _engineSettings.WebCredential == null || _exiting) return;
            var lan = LanDashboard.Addresses().FirstOrDefault(a => a.Address.ToString() == _engineSettings.WebAddress);
            if (lan == null) { WebStatus.Text = "Waiting for " + _engineSettings.WebAddress; return; }
            LanDashboard? candidate = null;
            candidate = new LanDashboard(lan,_engineSettings.WebPort,_engineSettings.WebCredential,
                command => Dispatcher.InvokeAsync(() => _web == candidate && !_exiting
                    ? DashboardAction(command) : throw new InvalidOperationException()).Task.Unwrap());
            _web = candidate;
            await candidate.StartAsync();
            WebStatus.Text = candidate.Info;
        }
        catch (Exception ex)
        {
            WebStatus.Text = ex.Message;
            if (_web != null) await _web.DisposeAsync();
            _web = null;
        }
        finally { _webBusy = false; }
    }

    private string WebRoute() => $"{(AdapterSelector.SelectedItem as AdapterRow)?.Name} → " +
        (OutputModeCombo.SelectedIndex > 0 ? $"ICS · {(TargetAdapterSelector.SelectedItem as AdapterRow)?.Name} · {GatewayIpBox.Text.Trim()}" : $"Wi-Fi · {SsidBox.Text}");

    private async Task<object> DashboardAction(WebCommand c)
    {
        if (!_databaseReady) throw new InvalidOperationException();
        DeviceRow Client() => _allDevices.Single(d => d.MacAddress == c.Mac);
        void RefreshClients()
        {
            SyncMonitorClientsAndPolicies();
            UpdateDeviceRowsFromEngine();
        }
        switch (c.Action)
        {
            case "state": break;
            case "access":
                var client = Client();
                if (c.Enabled && client.QuotaExceeded) throw new InvalidOperationException();
                _trafficEngine.SetDeviceInternetEnabled(client.MacAddress,c.Enabled);
                RefreshClients();
                break;
            case "limits":
                if (!NetworkPolicy.TryRate(c.Down ?? "",out var down) || !NetworkPolicy.TryRate(c.Up ?? "",out var up))
                    throw new ArgumentException();
                _trafficEngine.SetDeviceBandwidth(Client().MacAddress,(double)down,(double)up);
                RefreshClients();
                break;
            case "quota":
                if (c.Value is <= 0 or > 100000000 || c.Period is not ("Session" or "Daily" or "Weekly" or "Monthly"))
                    throw new ArgumentException();
                ApplyQuota(Client(),c.Value,"MB",c.Period);
                break;
            case "master":
                WebsiteFiltersToggle.IsChecked = c.Enabled;
                WebsiteFiltersToggle_Click(WebsiteFiltersToggle,new());
                break;
            case "remove":
                if (c.Rule != Guid.Empty)
                {
                    _engineSettings.SiteRules.RemoveAll(r => r.Id == c.Rule);
                    PoliciesChanged();
                }
                else
                {
                    _database.DeleteWebsiteBlockRule(c.Id);
                    _ = RefreshWebsiteBlockRulesAsync();
                }
                break;
            case "global":
                if (c.Id == 0) _database.AddWebsiteBlockRule(NormalizeWebsiteDomain(c.Domain ?? ""));
                else _database.SetWebsiteBlockRuleEnabled(c.Id,c.Enabled);
                _ = RefreshWebsiteBlockRulesAsync();
                break;
            case "switch":
                var rule = _engineSettings.SiteRules.Single(r => r.Id == c.Rule);
                StorePolicy(rule with { Enabled = c.Enabled });
                break;
            case "add":
                var clients = (c.Clients ?? []).Distinct().ToArray();
                if (clients.Any(mac => !_allDevices.Any(d => d.MacAddress == mac)) ||
                    c.Days is < 0 or > 127 || c.Start is < 0 or > 1439 || c.End is < 0 or > 1439 ||
                    c.Days != 0 && c.Start == c.End ||
                    !NetworkPolicy.TryRate(c.Down ?? "0",out var d) || !NetworkPolicy.TryRate(c.Up ?? "0",out var u) ||
                    c.Days == 0 && d+u==0 && clients.Length == 0 || c.Days != 0 && d+u!=0) throw new ArgumentException();
                var site = c.Domain == "*" && c.Days != 0 && clients.Length == 0 ? "*" : NormalizeWebsiteDomain(c.Domain ?? "");
                StorePolicy(new(Guid.NewGuid(), site,clients,c.Days,c.Start,c.End,(double)d,(double)u));
                break;
            case "start":
                if (c.Route != WebRoute() || _ethernetSharingActive || _startingRoute || _managedHotspot != null ||
                    _routeGate.CurrentCount == 0) throw new InvalidOperationException();
                if (OutputModeCombo.SelectedIndex > 0) await RunRouteChangeAsync(() => StartWiredAsync(c.Route));
                else await RunRouteChangeAsync(StartHotspotAsync);
                break;
            case "stop":
                if (_routeGate.CurrentCount == 0 || c.Route != WebRoute()) throw new InvalidOperationException();
                if (_ethernetSharingActive) await RunRouteChangeAsync(() => StopEthernetSharingInternalAsync("Stopped from web dashboard."));
                else if (_managedHotspot != null) await RunRouteChangeAsync(StopHotspotAsync);
                else throw new InvalidOperationException();
                break;
            default: throw new ArgumentException();
        }
        if (c.Action != "state")
            _database.RecordEvent(c.Action is "access" or "limits" or "quota" ? c.Mac : null,"WEB_ADMIN",c.Action);
        return new {
            status = RoutingIndicatorText.Text, route = WebRoute(), active = _ethernetSharingActive || _managedHotspot != null,
            master = _engineSettings.WebsiteFiltersEnabled, monthly = FormatUsage(_quotaState.MonthlyUsedBytes),
            clients = _allDevices.Select(d => new { mac = d.MacAddress, name = d.DeviceType, ip = d.IpAddress,
                online = d.IsOnline, access = d.InternetEnabled, spent = d.QuotaExceeded, monthly = d.MonthlyUsageText,
                quota = d.QuotaText, down = d.DownloadLimitMbps, up = d.UploadLimitMbps, speed = d.SpeedText }).ToArray(),
            global = _database.GetWebsiteBlockRules().Select(r => new {r.Id,r.Domain,enabled=r.IsEnabled}).ToArray(),
            policies = _engineSettings.SiteRules.ToArray(), visits = _database.GetSiteVisitReports(60), usage = _database.GetUsageByDevice(30)
        };
    }
}
