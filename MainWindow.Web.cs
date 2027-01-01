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
    private bool _replaceFactoryPassword;
    private long _retryWeb;
    private bool _allowLan;

    // Rotate the token on every grant so a request prepared before consent cannot use it.
    private void PermitDhcp_Checked(object sender, RoutedEventArgs e)
    {
        _routeToken = Guid.Empty;
        CurrentRouteToken();
    }

    // Review only opens a desktop control. Executing DHCP uses a separate one-shot permission.
    internal static void CheckNetworkReview(WebCommand c, Guid token, bool wifi, bool busy)
    {
        if (!c.Consent || c.RouteToken==Guid.Empty || c.RouteToken!=token) throw new DashboardConflictException();
        if (c.Preference is not ("repairDhcp" or "resetRouting" or "firewall")) throw new ArgumentException();
        if (c.Preference=="repairDhcp" && !wifi) throw new DashboardConflictException();
        if (c.Preference!="firewall" && busy) throw new SharingBusyException();
    }

    private void OpenLocalNetworkReview(WebCommand c)
    {
        CheckNetworkReview(c,CurrentRouteToken(),OutputModeCombo.SelectedIndex==0,HotspotBusy);
        if (_web==null || _webBusy || _exiting) throw new DashboardConflictException();
        var control=c.Preference switch { "repairDhcp"=>RepairDhcpButton, "resetRouting"=>ResetRoutingButton, _=>WebAllow };
        if (!control.IsEnabled) throw new DashboardConflictException();
        ShowFromTray();
        if (control==WebAllow) { MainTabControl.SelectedIndex=5; AboutTabs.SelectedIndex=2; }
        else MainTabControl.SelectedIndex=1;
        // Scrolling is intentional. Focusing a destructive button could turn a
        // stray Enter key on the host into an unrelated operation.
        Dispatcher.InvokeAsync(()=>control.BringIntoView(),System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void SavePublicCertificate(object sender, RoutedEventArgs e)
    {
        if (_webBusy || _web is not { } dashboard) return;
        var dialog=new Microsoft.Win32.SaveFileDialog {
            Filter="X.509 (*.cer)|*.cer", DefaultExt=".cer", FileName=$"RoutePilot-{dashboard.Url.Host}.cer"
        };
        if (dialog.ShowDialog(this)!=true || _web!=dashboard) return;
        try { System.IO.File.WriteAllBytes(dialog.FileName,dashboard.ExportPublicCertificate()); }
        catch (Exception ex) { ThemedMessageDialog.Show(ex.Message,"RoutePilot",MessageBoxButton.OK,MessageBoxImage.Warning); }
    }

    private void CopyWeb(object sender, RoutedEventArgs e)
    {
        if (_webBusy || _web == null) return;
        try { System.Windows.Clipboard.SetText(_web.Url.AbsoluteUri); }
        catch (Exception ex) { WebStatus.Text = _web.Info + "\n" + ex.Message; }
    }

    private void AllowWeb(object sender, RoutedEventArgs e)
    {
        if (_webBusy || _web is not { } current) return;
        if (ThemedMessageDialog.Show(T(
            $"Trust {current.Subnet}? Allow inbound HTTPS to {current.Url} for RoutePilot on all Windows network profiles, including Public, until you stop web or exit.",
            $"هل تثق بهذه الشبكة {current.Subnet}؟ السماح باتصالات HTTPS الواردة إلى {current.Url} للتطبيق في كل ملفات الشبكة حتى العامة، لحين إيقاف الويب أو الخروج."),
            "Windows Firewall", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes ||
            _webBusy || _web != current) return;
        try
        {
            DashboardFirewall.Allow(current);
            _allowLan = true;
            WebStatus.Text = current.Info + T("\nFirewall rule added for ", "\nتمت إضافة قاعدة جدار الحماية للشبكة ") + current.Subnet;
        }
        catch (Exception ex) { WebStatus.Text = current.Info + "\nWindows Firewall: " + ex.Message; }
    }

    private void CloseWebFirewall()
    {
        if (!_allowLan) return;
        DashboardFirewall.Remove();
        _allowLan = false;
    }


    private void DashboardLoaded(object sender, RoutedEventArgs e)
    {
        try { DashboardFirewall.Remove(); } // clean up after an ungraceful exit
        catch (Exception ex) { WebStatus.Text = "Windows Firewall: " + ex.Message; }
        UpdatePasswordHint();
        WebPort.Text = _engineSettings.WebPort.ToString();
        IdleMinutes.ItemsSource = new[]{"5","10","15","30","60","120"};
        ShowSessionOptions(SavedSessionOptions());
        RefreshWebAddresses();
        WebAddress.DropDownOpened += (_,_) => RefreshWebAddresses();
        RetryWeb();
    }

    private void RefreshWebAddresses()
    {
        var selected = WebAddress.SelectedItem as string ?? _engineSettings.WebAddress;
        var addresses = LanDashboard.Addresses().Select(a => a.Address.ToString()).Distinct().ToList();
        WebAddress.ItemsSource = addresses;
        WebAddress.SelectedItem = selected == null ? addresses.FirstOrDefault() : addresses.FirstOrDefault(a => a == selected);
    }

    private SessionOptions SavedSessionOptions() => new(_engineSettings.IdleMinutes, _engineSettings.MaxSessionHours,
        _engineSettings.AllowRememberMe, _engineSettings.RenewSession, _engineSettings.LogoutOnIdle);

    private SessionOptions? EditedSessionOptions() =>
        int.TryParse(IdleMinutes.Text, out var idle) && int.TryParse(MaxHours.Text, out var hours)
            ? new(idle, hours, RememberAllowed.IsChecked == true, RenewOnInput.IsChecked == true, ExpireIdle.IsChecked == true)
            : null;

    private void ShowSessionOptions(SessionOptions value)
    {
        var minutes = value.IdleMinutes is >= 1 and <= 1440 ? value.IdleMinutes : 10;
        IdleMinutes.SelectedItem = minutes.ToString();
        IdleMinutes.Text = minutes.ToString();
        MaxHours.Text = value.MaxHours.ToString();
        RememberAllowed.IsChecked = value.AllowRemember;
        RenewOnInput.IsChecked = value.Renew;
        ExpireIdle.IsChecked = value.LogoutOnIdle;
    }

    private void SetSessionOptions(SessionOptions value)
    {
        _engineSettings.IdleMinutes = value.IdleMinutes;
        _engineSettings.MaxSessionHours = value.MaxHours;
        _engineSettings.AllowRememberMe = value.AllowRemember;
        _engineSettings.RenewSession = value.Renew;
        _engineSettings.LogoutOnIdle = value.LogoutOnIdle;
    }

    private void RetryWeb()
    {
        if (_webBusy || _replaceFactoryPassword || _exiting || _engineSettings.WebAddress == null || Environment.TickCount64 < _retryWeb) return;
        _retryWeb = Environment.TickCount64 + 15000;
        if (_web == null || !LanDashboard.Addresses().Any(a => a.Address.ToString() == _engineSettings.WebAddress && a.PrefixLength == _web.Subnet.PrefixLength))
            _ = StartWebAsync();
    }

    private void UpdatePasswordHint() =>
        WebPasswordHint.SetBinding(System.Windows.Controls.TextBlock.TextProperty,
            new System.Windows.Data.Binding(_engineSettings.WebCredential == null ? "[RPInitialPassword]" : "[RPSavedPassword]")
            { Source = UiLanguage.Current, Mode = System.Windows.Data.BindingMode.OneWay });

    private async void EnableWeb(object sender, RoutedEventArgs e)
    {
        if (_webBusy) return;
        if (WebAddress.SelectedItem is not string address || !int.TryParse(WebPort.Text,out int port) ||
            port is < 1024 or > 65535 || (WebPassword.Password.Length == 0
                ? _engineSettings.WebCredential == null : !LanDashboard.ValidNewPassword(WebPassword.Password)))
        {
            WebStatus.Text = T("Select a LAN IP, port 1024–65535 and a new password of 8–128 characters.",
                "اختر عنوانًا محليًا ومنفذًا بين 1024 و65535 وكلمة مرور جديدة من 8 إلى 128 حرفًا.");
            return;
        }
        if (EditedSessionOptions() is not { Valid: true } options)
        {
            WebStatus.Text=T("Choose 1–1440 idle minutes and 1–168 maximum hours. The idle period must fit inside the lifetime.",
                "اختر من ١ إلى ١٤٤٠ دقيقة للخمول ومن ساعة إلى ١٦٨ ساعة للعمر الأقصى. يجب ألا يتجاوز الخمول العمر الأقصى.");
            return;
        }
        var oldOptions = SavedSessionOptions();
        var old = (_engineSettings.WebAddress, _engineSettings.WebPort, _engineSettings.WebCredential);
        SetSessionOptions(options);
        _engineSettings.WebAddress = address;
        _engineSettings.WebPort = port;
        if (WebPassword.Password.Length > 0)
            _engineSettings.WebCredential = LanDashboard.CreateCredential(WebPassword.Password);
        try { WriteSettings(); }
        catch (Exception ex)
        {
            SetSessionOptions(oldOptions);
            (_engineSettings.WebAddress, _engineSettings.WebPort, _engineSettings.WebCredential) = old;
            WebStatus.Text = T("Web settings were not saved. ", "تعذر حفظ إعدادات الويب. ") + ex.Message;
            return;
        }
        UpdatePasswordHint();
        WebPassword.Clear();
        await StartWebAsync();
    }

    private async void DisableWeb(object sender, RoutedEventArgs e)
    {
        if (_webBusy) return;
        // Stopping the listener must not revert a custom password to the default.
        _engineSettings.WebAddress = null;
        SaveEngineSettings();
        await StartWebAsync();
    }

    private Task _webTransition = Task.CompletedTask;
    private Task StartWebAsync() => _webTransition = ChangeWebAsync();

    private async Task CloseDashboardAsync()
    {
        try
        {
            await _webTransition;
            var dashboard = _web;
            _web = null;
            ClearImport();
            ClearReview();
            if (dashboard != null) await dashboard.DisposeAsync();
        }
        catch (Exception ex) { System.Diagnostics.Trace.TraceError(ex.ToString()); }
    }

    private async Task ChangeWebAsync()
    {
        _webBusy = true;
        PermitDhcp.IsChecked = false;
        PermitDhcp.IsEnabled = ExportCertificate.IsEnabled = WebCopy.IsEnabled = WebAllow.IsEnabled = false;
        try
        {
            var previous = _web;
            _web = null;
            ClearImport();
            ClearReview();
            if (previous != null) await previous.DisposeAsync();
            CloseWebFirewall();
            WebStatus.Text = T("Web dashboard off","لوحة الويب متوقفة");
            if (_engineSettings.WebAddress == null || _engineSettings.WebCredential == null || _exiting) return;
            var savedCredential = _engineSettings.WebCredential;
            _replaceFactoryPassword = await Task.Run(() => LanDashboard.UsesFactoryPassword(savedCredential));
            if (_replaceFactoryPassword)
            {
                WebStatus.Text = T("Web access is off. Replace the former default password on this PC and enable web again.",
                    "لوحة الويب متوقفة. غيّر كلمة المرور الافتراضية القديمة على هذا الكمبيوتر ثم فعّل الويب مجددًا.");
                return;
            }
            if (_exiting || _engineSettings.WebCredential != savedCredential) return;
            var lan = LanDashboard.Addresses().FirstOrDefault(a => a.Address.ToString() == _engineSettings.WebAddress);
            if (lan == null) { WebStatus.Text = T("IP unavailable. Re-select a connected LAN address and enable again, or wait for ", "العنوان غير متاح. اختر عنوانًا متصلًا وأعد التفعيل أو انتظر ") + _engineSettings.WebAddress; return; }
            LanDashboard? candidate = null;
            candidate = new LanDashboard(lan,_engineSettings.WebPort,_engineSettings.WebCredential,
                (command, requireSession) => Dispatcher.InvokeAsync(() =>
                {
                    requireSession();
                    if (_web != candidate || _exiting || _webBusy) throw new InvalidOperationException();
                    return DashboardAction(command);
                }).Task.Unwrap(), () => "redwood", () => _engineSettings.InterfaceLanguage,
                (credential, requireSession) => Dispatcher.InvokeAsync(() =>
                {
                    requireSession();
                    if (_exiting || _web != candidate || _webBusy) throw new InvalidOperationException();
                    var previous = _engineSettings.WebCredential;
                    _engineSettings.WebCredential = credential;
                    try { WriteSettings(); }
                    catch { _engineSettings.WebCredential = previous; throw; }
                    PermitDhcp.IsChecked = false;
                    UpdatePasswordHint();
                }).Task, sessionOptions:SavedSessionOptions(),
                persistOptions:(next, requireSession) => Dispatcher.InvokeAsync(() =>
                {
                    requireSession();
                    var previousOptions = SavedSessionOptions();
                    if (_exiting || _web != candidate || _webBusy || EditedSessionOptions() != previousOptions)
                        throw new InvalidOperationException();
                    SetSessionOptions(next);
                    try { WriteSettings(); }
                    catch { SetSessionOptions(previousOptions); throw; }
                    ShowSessionOptions(next);
                }).Task,
                accounts:new DashboardAccounts(_engineSettings.WebAccounts,(users,validate)=>Dispatcher.InvokeAsync(()=>
                {
                    validate();
                    if (_exiting || _web!=candidate || _webBusy) throw new InvalidOperationException();
                    var old=_engineSettings.WebAccounts;
                    _engineSettings.WebAccounts=users;
                    try { WriteSettings(); }
                    catch { _engineSettings.WebAccounts=old;throw; }
                }).Task,mac=>Dispatcher.InvokeAsync(()=>_allDevices.Any(d=>d.MacAddress==mac)).Task),
                transfer:(request,validate)=>Dispatcher.InvokeAsync(()=>
                {
                    if (_web!=candidate) throw new InvalidOperationException();
                    validate();
                    return request.Operation is "review" or "maintain" ? ReviewMaintenance(request,validate)
                        : Task.FromResult(TransferDevices(request,validate));
                }).Task.Unwrap(),
                clientSummary:(mac, requireSession)=>Dispatcher.InvokeAsync(()=>
                {
                    requireSession();
                    if (_web!=candidate || _exiting || _webBusy) throw new InvalidOperationException();
                    return ClientSummary(mac);
                }).Task,
                audit:(name,action)=>Dispatcher.InvokeAsync(()=>RecordHealth("WEB_ACCOUNT",name+" · "+action)));
            _web = candidate;
            await candidate.StartAsync();
            WebStatus.Text = candidate.Info + "\n" + UiLanguage.Current[candidate.UsesTrustedCertificate ? "TrustedCertificate" : "LocalCertificate"] + T("\nLocal HTTPS check passed. Connect from ", "\nنجح اختبار HTTPS المحلي. اتصل من شبكة ") + candidate.Subnet;
            PermitDhcp.IsEnabled = ExportCertificate.IsEnabled = WebCopy.IsEnabled = WebAllow.IsEnabled = true;
        }
        catch (Exception ex)
        {
            WebStatus.Text = $"HTTPS {_engineSettings.WebAddress}:{_engineSettings.WebPort} — " + ex.GetBaseException().Message;
            var failed = _web;
            _web = null;
            ClearImport();
            ClearReview();
            if (failed != null)
            {
                try { await failed.DisposeAsync(); }
                catch (Exception cleanup) { System.Diagnostics.Trace.TraceError(cleanup.ToString()); }
            }
        }
        finally { _webBusy = false; }
    }

    // Labels can stay identical when Windows replaces an adapter.
    private readonly record struct AdapterIdentity(string Id,string Status,string Address,string Gateway);
    private static AdapterIdentity? RouteAdapter(object? item) => item is AdapterRow a
        ? new(a.Id,a.Status,a.IPv4,a.DefaultGatewayIPv4) : null;
    private (AdapterIdentity? Source, AdapterIdentity? Target, string Label, int Revision, bool Waiting, bool Active) _routeIdentity;
    private Guid _routeToken;

    private Guid CurrentRouteToken()
    {
        var identity = (RouteAdapter(AdapterSelector.SelectedItem),
            RouteAdapter(TargetAdapterSelector.SelectedItem), WebRoute(), _routeRevision,
            WaitingForSavedRoute, _ethernetSharingActive || _managedHotspot != null);
        if (_routeIdentity != identity || _routeToken == Guid.Empty)
        {
            if (_routeToken != Guid.Empty) PermitDhcp.IsChecked = false;
            _routeIdentity = identity;
            _routeToken = Guid.NewGuid();
        }
        return _routeToken;
    }

    private string WebRoute() => $"{(AdapterSelector.SelectedItem as AdapterRow)?.Name} → " +
        (OutputModeCombo.SelectedIndex > 0 ? $"ICS · {(TargetAdapterSelector.SelectedItem as AdapterRow)?.Name} · {GatewayIpBox.Text.Trim()}" : $"Wi-Fi · {SsidBox.Text}");

    private object ClientSummary(string mac)
    {
        var d=_allDevices.Single(d=>d.MacAddress==mac);
        var group=_quotaState.Policies.For(mac);
        var snapshot=_trafficEngine.GetDevice(mac);
        return new { language=_engineSettings.InterfaceLanguage,name=d.DeviceType,mac=d.MacAddress,
            monthly=d.MonthlyUsageText,quota=d.QuotaText,quotaPercent=d.UsesGroupQuota ? null : d.QuotaPercent,speed=d.SpeedText,
            overviewPercent=d.QuotaPercent,
            group=group?.Name, renewal=group?.Renewal(DateTime.Today).ToString("yyyy-MM-dd"),
            limits=snapshot==null?(EffectiveAccess?)null:_quotaState.Policies.Resolve(snapshot) };
    }

    private readonly DeviceEdits _deviceEdits = new();
    private Guid DeviceToken(DeviceRow row) => _trafficEngine.GetDevice(row.MacAddress) is { } device
        ? _deviceEdits.Version(device, row.UserAlias, GetDeviceQuotaPeriod(row.MacAddress),
            _engineSettings.DeviceBlocksEnabled(row.MacAddress), _quotaState.Policies.For(row.MacAddress)?.Id,
            _quotaState.UnitFor(row.MacAddress),
            _quotaState.DeviceQuotaPeriodKeys.GetValueOrDefault(row.MacAddress))
        : Guid.Empty;

    private async Task<object> DashboardAction(WebCommand c)
    {
        if (!_databaseReady) throw new InvalidOperationException();
        DeviceRow Client() => _allDevices.Single(d => d.MacAddress == c.Mac);
        void RefreshClients()
        {
            SyncMonitorClientsAndPolicies();
            UpdateDeviceRowsFromEngine();
        }
        // Check against the live editor on the WPF thread immediately before writing.
        if (c.Action is "access" or "limits" or "quota" or "rename" or "resetSession" or "group")
        {
            var row = _allDevices.SingleOrDefault(d => d.MacAddress == c.Mac) ?? throw new DashboardConflictException();
            DeviceEdits.Require(c.DeviceToken, DeviceToken(row), HasDesktopDraft(row.MacAddress, c.Action));
        }
        switch (c.Action)
        {
            case "state": break;
            case "wifiCredentials":
            case "wifiLimit":
                ChangeHotspot(c);
                break;
            case "health": return await ReadHealthAsync();
            case "repairDhcp":
                CheckNetworkReview(c, CurrentRouteToken(), OutputModeCombo.SelectedIndex == 0, HotspotBusy);
                if (c.Preference != "repairDhcp" || PermitDhcp.IsChecked != true || _web == null || _webBusy ||
                    _replaceFactoryPassword || _engineSettings.WebCredential == null)
                    throw new DashboardConflictException();
                if (_trafficMonitor?.IsRunning == true || !HotspotConfirmedOff()) throw new SharingBusyException();
                PermitDhcp.IsChecked = false;
                bool running = false;
                await RunRouteChangeAsync(async () => { running = await RepairWifiServiceAsync(); });
                return new { running };
            case "reviewNetwork":
                OpenLocalNetworkReview(c);
                return new { opened=true };
            case "updateStatus": return DashboardUpdate(c);
            case "updateControl":
                var updated=DashboardUpdate(c);
                _database.RecordEvent(null,"WEB_ADMIN","update "+c.Preference);
                return updated;
            case "preference":
                await ChangePreference(c);
                break;
            case "icons":
            {
                if(c.Clients is not { Length: >0 and <=24 })throw new ArgumentException();
                var requested=c.Clients.Where(d=>SiteIcons.Normalize(d)==d && d!=null).ToHashSet(StringComparer.Ordinal);
                var policies=_engineSettings.SiteRules.Select(r=>r.Domain).ToArray();
                var known=await Task.Run(()=>_database.RecordedIconHosts(requested.ToArray())
                    .Concat(_database.GetWebsiteBlockRules().Select(x=>x.Domain)).Concat(policies)
                    .Where(requested.Contains).Distinct().ToArray());
                var icons=known.ToDictionary(host=>host,host=>SiteIcons.Shared.Get(host));
                try { await Task.WhenAll(icons.Values).WaitAsync(TimeSpan.FromMilliseconds(1500)); }
                catch (TimeoutException) { /* Return icons that are already available. */ }
                return icons.Where(pair=>pair.Value.IsCompletedSuccessfully && pair.Value.Result!=null)
                    .ToDictionary(pair=>pair.Key,pair=>Convert.ToBase64String(pair.Value.Result!));
            }
            case "deleteProfile":
            case "deleteGroup":
            case "resetGroup":
            case "saveProfile":
            case "saveGroup":
                if (c.Policy==null) throw new ArgumentException();
                if (GroupHost.Content is GroupsEditor || c.Policy.Revision != DashboardPolicyEdit.Version(_quotaState.Policies))
                    throw new DashboardConflictException();
                CommitGroupPolicy(p =>
                {
                    if (c.Action is "saveProfile" or "saveGroup") c.Policy.Apply(p,c.Action=="saveProfile");
                    else c.Policy.Manage(p,c.Action);
                });
                break;
            case "resetSession":
                ResetClientSession(Client(), selectDevice: false);
                break;
            case "editFull":
                _database.EditFullRule(c.Id,NormalizeWebsiteDomain(c.Domain ?? ""));
                _ = RefreshWebsiteBlockRulesAsync();
                break;
            case "rename":
                var device = Client();
                if (c.Alias is not { Length: <= 64 } || c.Alias.Any(char.IsControl)) throw new ArgumentException();
                _database.SaveDeviceName(device.MacAddress, c.Alias.Trim());
                foreach (var connected in _devices.Where(d => d.MacAddress == device.MacAddress))
                {
                    connected.UserAlias = c.Alias.Trim();
                    connected.DeviceType = connected.UserAlias.Length > 0 ? connected.UserAlias :
                        string.IsNullOrWhiteSpace(connected.DetectedName) ? "Unknown" : connected.DetectedName;
                }
                LoadManagementDeviceRows(_lastDiscoveredClients.Select(x => new DiscoveredClient(x.MacAddress,x.IpAddresses,string.Empty)).ToList());
                break;
            case "reports":
                if (c.From == null || c.To == null || c.From > c.To || (c.To.Value.Date - c.From.Value.Date).Days >= DatabaseService.MaxReportDays ||
                    c.From.Value.Year < 2000 || c.To.Value.Year > 2200) throw new ArgumentException();
                var from = DateTime.SpecifyKind(c.From.Value.Date,DateTimeKind.Unspecified);
                var to = DateTime.SpecifyKind(c.To.Value.Date,DateTimeKind.Unspecified);
                if (c.Mac!=null && !IsValidUnicastMac(c.Mac)) throw new ArgumentException();
                // Only read and return the selected report. Older clients omit Period for a bundle.
                if (c.Period == "detail") return await Task.Run<object>(() => new {
                    sessions=_database.GetSessionReports(30,from,to,c.Mac),
                    requests=_database.GetSiteVisitReports(60,from,to,c.Mac) });
                if (c.Period == "requests") return await Task.Run<object>(() => new { requests=_database.GetSiteVisitReports(DatabaseService.RequestRows,from,to,c.Mac) });
                if (c.Period == "hourly") return await Task.Run<object>(() => new {
                    hourly=_database.GetHourlyUsage(24,c.Mac,from,to).OrderByDescending(h=>h.HourLocal)
                        .Select(h=>new { timestamp=h.HourLocal.ToString("yyyy-MM-dd HH:mm"),download=FormatUsage(h.DownloadBytes),
                            upload=FormatUsage(h.UploadBytes),total=FormatUsage(h.TotalBytes),h.DownloadBytes,h.UploadBytes,h.TotalBytes }).ToArray() });
                if (c.Period == "events") return await Task.Run<object>(() => new { events=_database.GetEventReports(DatabaseService.EventRows,from,to,c.Mac) });
                if (c.Period == "alerts") return await Task.Run<object>(() => new { alerts=_database.GetQuotaAlertReports(DatabaseService.AlertRows,from,to,c.Mac) });
                if (c.Period == "sessions") return await Task.Run<object>(() => new {
                    sessions=_database.GetSessionReports(DatabaseService.SessionRows,from,to,c.Mac), connectedSeconds=_database.ConnectedSeconds(from,to,c.Mac) });
                if (c.Period == "blocked") return await Task.Run<object>(() => new { blocked=_database.GetSiteVisitReports(DatabaseService.RequestRows,from,to,c.Mac,true) });
                if (c.Period is "domains" or "deniedDomains")
                    return await Task.Run<object>(() => new { ranks=_database.RequestedDomains(from,to,c.Mac,c.Period=="deniedDomains") });
                var prior = from.AddDays(-(to-from).Days-1);
                if (c.Period == "usage") return await Task.Run<object>(() => new {
                    usage = _database.GetUsageByDevice(30,c.Mac,from,to),
                    previous = _database.GetUsageByDevice(30,c.Mac,prior,from.AddDays(-1)).Sum(r=>r.TotalBytes) });
                if (c.Period!=null) throw new ArgumentException();
                return await Task.Run<object>(() => new {
                    usage = _database.GetUsageByDevice(30,c.Mac,from,to),
                    previous = _database.GetUsageByDevice(30,c.Mac,prior,from.AddDays(-1)).Sum(r=>r.TotalBytes),
                    sessions = _database.GetSessionReports(500,from,to,c.Mac),
                    connectedSeconds = _database.ConnectedSeconds(from,to,c.Mac),
                    requests = _database.GetSiteVisitReports(1000,from,to,c.Mac),
                    events = _database.GetEventReports(500,from,to,c.Mac),
                    alerts = _database.GetQuotaAlertReports(500,from,to,c.Mac)
                });
            case "access":
                var client = Client();
                if (c.Enabled && client.QuotaExceeded) throw new InvalidOperationException();
                SaveDeviceAccess(client.MacAddress,c.Enabled);
                RefreshClients();
                break;
            case "limits":
                if (!NetworkPolicy.TryRate(c.Down ?? "",out var down) || !NetworkPolicy.TryRate(c.Up ?? "",out var up))
                    throw new ArgumentException();
                _trafficEngine.SetDeviceBandwidth(Client().MacAddress,(double)down,(double)up);
                if (_editingMac == c.Mac) LoadSpeedEditor(_trafficEngine.GetDevice(Client().MacAddress));
                RefreshClients();
                break;
            case "quota":
                if (c.Value is <= 0 or > 100000000 || c.Period is not ("Session" or "Daily" or "Weekly" or "Monthly"))
                    throw new ArgumentException();
                if (c.Unit is not (null or "MB" or "GB") || QuotaToBytes(c.Value, c.Unit ?? "MB") < 1) throw new ArgumentException();
                ApplyQuota(Client(),c.Value,c.Unit ?? "MB",c.Period);
                if (_editingMac == c.Mac) LoadQuotaEditor(Client());
                break;
            case "filter":
                var toggle = c.Domain switch
                {
                    "adult" => AdultSitesToggle, "dns" => LocalDnsToggle, "quic" => QuicToggle,
                    "encrypted" => SecureDnsToggle, "ndpi" => NdpiToggle, _ => throw new ArgumentException()
                };
                toggle.IsChecked=c.Enabled;
                WebsiteFiltersToggle_Click(toggle,new());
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
            case "group":
                _engineSettings.DeviceBlockGroups[Client().MacAddress] = c.Enabled;
                SaveEngineSettings();
                _ = RefreshWebsiteBlockRulesAsync();
                break;
            case "global":
                if (c.Id == 0) _database.AddWebsiteBlockRule(NormalizeWebsiteDomain(c.Domain ?? ""));
                else _database.SetWebsiteBlockRuleEnabled(c.Id,c.Enabled);
                _ = RefreshWebsiteBlockRulesAsync();
                break;
            case "switch":
                var rule = _engineSettings.SiteRules.Single(r => !r.Limited && r.Id == c.Rule);
                StorePolicy(rule with { Enabled = c.Enabled });
                break;
            case "add":
                var clients = (c.Clients ?? []).Distinct().ToArray();
                if (clients.Any(mac => !_allDevices.Any(d => d.MacAddress == mac)) ||
                    c.Days is < 0 or > 127 || c.Start is < 0 or > 1439 || c.End is < 0 or > 1439 ||
                    c.Days != 0 && c.Start == c.End ||
                    c.Down != null || c.Up != null || c.Days == 0 && clients.Length == 0) throw new ArgumentException();
                var editing = c.Rule == Guid.Empty ? null : _engineSettings.SiteRules.Single(r=>r.Id==c.Rule && !r.Limited);
                var site = NormalizeWebsiteDomain(c.Domain ?? "");
                if (c.Days == 0 && _engineSettings.SiteRules.Any(existing =>
                    existing.Id != c.Rule && RuleTab(existing) == 2 && existing.Domain == site && clients.Any(existing.AppliesTo)))
                    throw new ArgumentException("Duplicate device rule");
                StorePolicy(new(editing?.Id ?? Guid.NewGuid(), site,clients,c.Days,c.Start,c.End,0,0,editing?.Enabled ?? true));
                break;
            case "cancelRestore":
                if (c.RouteToken != CurrentRouteToken()) throw new InvalidOperationException();
                CancelRouteRestore();
                break;
            case "start":
                if (WaitingForSavedRoute || c.RouteToken != CurrentRouteToken() || c.Route != WebRoute() || _ethernetSharingActive || _startingRoute || _managedHotspot != null ||
                    _routeGate.CurrentCount == 0) throw new InvalidOperationException();
                if (OutputModeCombo.SelectedIndex > 0) await RunRouteChangeAsync(() => StartWiredAsync(c.Route));
                else await RunRouteChangeAsync(StartHotspotAsync);
                break;
            case "stop":
                if (_routeGate.CurrentCount == 0 || c.RouteToken != CurrentRouteToken() || c.Route != WebRoute()) throw new InvalidOperationException();
                if (_ethernetSharingActive) await RunRouteChangeAsync(() => StopEthernetSharingInternalAsync("Stopped from web dashboard."));
                else if (_managedHotspot != null) await RunRouteChangeAsync(StopHotspotAsync);
                else throw new InvalidOperationException();
                break;
            default: throw new ArgumentException();
        }
        if (c.Action != "state")
            _database.RecordEvent(c.Action is "resetSession" or "rename" or "access" or "limits" or "quota" or "group" ? c.Mac : null,"WEB_ADMIN",c.Action);
        bool compact = c.Action == "state" && c.DevicesOnly;
        var accessHistory = await Task.Run(_database.LastAllowedDevices);
        var data = compact ? null : await Task.Run(() => new {
            Rules = _database.GetWebsiteBlockRules(),
            Events = _database.GetEventReports(5).Select(e=>new {e.Timestamp,e.EventType}).ToArray(),
            Hourly = _database.GetHourlyUsage(24).Select(h=>new { h.HourLabel,h.DownloadBytes,h.UploadBytes }).ToArray(),
            Visits = _database.GetSiteVisitReports(60), Usage = _database.GetUsageByDevice(30)
        });

        var now = DateTime.Now;
        _deviceEdits.Retain(_allDevices.Select(d => d.MacAddress));
        var devices = new {
            policyRevision = DashboardPolicyEdit.Version(_quotaState.Policies),
            profiles = _quotaState.Policies.Profiles.ToArray(),
            groups = _quotaState.Policies.Groups.Select(g=>new {
                g.Id,g.ProfileId,g.ShareSpeed,g.AfterDown,g.AfterUp,g.CarryOver,g.RenewalDay,allowanceMb=g.Allowance/1048576m,extraMb=g.Extra/1048576m,
                g.Name, members=g.Members, g.Shared, g.Spent, used=FormatUsage(g.Used), limit=FormatUsage(g.AvailableBytes),
                percent=g.AvailableBytes>0 ? Math.Min(100,100d*g.Used/g.AvailableBytes) : 0,
                renew=g.Renewal(now).ToString("yyyy-MM-dd"), profile=_quotaState.Policies.Profiles.Find(p=>p.Id==g.ProfileId)?.Name
            }).ToArray(),
            clients = _allDevices.OrderBy(d => d.IsUnknown).ThenBy(d => d.DeviceType).ThenBy(d => d.MacAddress)
                .Select(d =>
            {
                var editor = QuotaEditorValues(d.MacAddress);
                return new { mac = d.MacAddress, name = d.DeviceType, unknown = d.IsUnknown, ip = d.IpAddress,
                deviceToken = DeviceToken(d), period = editor.Period, amount = editor.Amount, unit = editor.Unit,
                effective = _quotaState.Policies.For(d.MacAddress)!=null && _trafficEngine.GetDevice(d.MacAddress) is { } snap ?
                    _quotaState.Policies.Resolve(snap) : (EffectiveAccess?)null,
                reviewAccess = NeedsAccessReview(d, accessHistory),
                overviewPercent = d.QuotaPercent,
                deviceBlocks = _engineSettings.DeviceBlocksEnabled(d.MacAddress),
                online = d.IsOnline, access = d.InternetEnabled, spent = d.QuotaExceeded, monthly = d.MonthlyUsageText,
                quota = d.QuotaText, quotaPercent = d.UsesGroupQuota ? null : d.QuotaPercent,
                down = d.DownloadLimitMbps, up = d.UploadLimitMbps, speed = d.SpeedText };
            }).ToArray(),
        };
        if (data == null) return new {
            language = _engineSettings.InterfaceLanguage, accessLoadFailed = _trafficEngine.AccessLoadFailed,
            waiting = WaitingForSavedRoute, observed = _routeObserved, starting = _startingRoute,
            active = _ethernetSharingActive || _managedHotspot != null,
            devices.policyRevision, devices.profiles, devices.groups, devices.clients
        };
        var adapter = AdapterSelector.SelectedItem as AdapterRow;
        var mapSource=FindAdapterById(_ethernetSharingActive?_icsSourceAdapterId:_selectedAdapter?.Id);
        var mapOutput=_ethernetSharingActive?FindAdapterById(_icsTargetAdapterId)?.TargetLabel:
            _managedHotspot!=null?"Wi-Fi":null;
        bool? internet=null;
        try
        {
            internet = Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel()
                == Windows.Networking.Connectivity.NetworkConnectivityLevel.InternetAccess;
        }
        catch { /* Windows can return no connectivity information during transitions. */ }
        var full = data.Rules;
        var routeToken = CurrentRouteToken();
        return new {
            language = _engineSettings.InterfaceLanguage, version = CurrentAppVersion().ToString(),
            reportToday = DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture),
            preferences = CurrentPreferences(), retentionDays = _engineSettings.RetentionDays,
            accessLoadFailed = _trafficEngine.AccessLoadFailed,
            mapSource=mapSource?.Name,upstream=mapSource?.DefaultGatewayIPv4,mapOutput,
            internet, source = adapter?.Name, sourceState = adapter?.Status,
            targetState = (TargetAdapterSelector.SelectedItem as AdapterRow)?.Status,
            dnsServers = new[]{_engineSettings.PrimaryDns,_engineSettings.SecondaryDns},
            filters = new { adult=_engineSettings.BlockAdultSites, dns=_engineSettings.LocalDnsEnabled,
                quic=_engineSettings.ReduceQuicDiscovery, encrypted=_engineSettings.LimitEncryptedDns, ndpi=_engineSettings.UseNdpi },
            error = _trafficMonitor?.EnforcementError ?? _trafficMonitor?.FailureMessage,
            target = (TargetAdapterSelector.SelectedItem as AdapterRow)?.Name,
            gateway = GatewayIpBox.Text, dns = _engineSettings.LocalDnsEnabled,
            speed = FormatSpeed(_trafficEngine.Devices.Sum(d=>d.DownloadKbps), _trafficEngine.Devices.Sum(d=>d.UploadKbps)),
            lanMbps=_trafficMonitor?.LanMbps??0,lanTotal=FormatUsage(_trafficMonitor?.LanBytes??0),
            events = data.Events,
            hourly = data.Hourly,
            hotspot = new { wifi = OutputModeCombo.SelectedIndex == 0, busy = HotspotBusy,
                allowRepair = PermitDhcp.IsChecked == true,
                name = SsidBox.Text.Trim(), limitMb = _quotaState.TotalQuotaGb * 1024m },
            waiting = WaitingForSavedRoute, routeToken,
            observed = _routeObserved, conflicts=_conflicts, status = RoutingIndicatorText.Text, starting = _startingRoute, route = WebRoute(), active = _ethernetSharingActive || _managedHotspot != null,
            master = _engineSettings.WebsiteFiltersEnabled, monthly = FormatUsage(_quotaState.MonthlyUsedBytes),
            devices.policyRevision, devices.profiles, devices.groups, devices.clients,
            global = full.Select(r => new {r.Id,r.Domain,enabled=r.IsEnabled}).ToArray(),
            policies = _engineSettings.SiteRules.Where(r => !r.Limited).Select(r => new {
                r.Id, r.Domain, r.Enabled, r.Clients, r.Days, r.Start, r.End,
                inWindow = r.Active(now),
                full = full.Any(f => f.IsEnabled && NetworkPolicy.MatchesSite(f.Domain,r.Domain)),
                paused = RuleTab(r) == 2 ? r.Clients.Where(m => !_engineSettings.DeviceBlocksEnabled(m)).ToArray() : Array.Empty<string>()
            }).ToArray(), visits = data.Visits, usage = data.Usage
        };
    }
}
