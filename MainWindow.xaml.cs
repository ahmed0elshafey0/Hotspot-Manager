using System.IO;
using IOPath = System.IO.Path;
using System.Diagnostics;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Data;
using Microsoft.Win32;
using System.Text;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using ComboBox = System.Windows.Controls.ComboBox;
using Orientation = System.Windows.Controls.Orientation;
using Point = System.Windows.Point;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using System.Windows.Shapes;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;
using HotspotManager.Engine;
using HotspotManager.Models;
using HotspotManager.Services;

namespace HotspotManager;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<AdapterRow> _adapters = new();
    // Excludes Windows Wi-Fi Direct virtual adapters from the user-selectable target list.
    private readonly ObservableCollection<AdapterRow> _targetAdapters = new();
    private readonly ObservableCollection<DeviceRow> _devices = new();
    private readonly ObservableCollection<DeviceRow> _allDevices = new();
    private ICollectionView? _allDevicesView;
    private readonly DatabaseService _database = new();
    private bool _databaseReady;
    private readonly HashSet<string> _previousOnlineMacs = new(StringComparer.OrdinalIgnoreCase);
    // Treat the first successful scan as a baseline so startup does not trigger false connection alerts.
    private bool _hasCompletedInitialDeviceScan;
    private AdapterRow? _selectedAdapter;
    private NetworkOperatorTetheringManager? _tetheringManager;
    private readonly InternetConnectionSharingService _icsSharingService = new();
    private bool _ethernetSharingActive;
    private bool _refreshingAdapters;
    private bool _suppressTargetModeSync;
    private bool _sourceSelectionExplicit;
    private string? _icsSourceAdapterId;
    private string? _icsTargetAdapterId;
    private L2HotspotTrafficMonitor? _trafficMonitor;
    private readonly TrafficEngine _trafficEngine = new();
    private readonly DispatcherTimer _quotaTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _deviceRefreshTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly string _quotaStatePath = IOPath.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HotspotManager", "quota-state.json");
    private readonly string _engineSettingsPath = IOPath.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HotspotManager", "engine-settings.json");
    private readonly StateFile _settingsFile = new(), _quotaFile = new();
    private EngineSettings _engineSettings = new();
    private QuotaState _quotaState = new();
    private List<HotspotClientAddresses> _lastDiscoveredClients = new();
    private long _lastMeterTick = Stopwatch.GetTimestamp();
    private long _nextGatewayRecovery;
    private bool _quotaStopRequested;
    private readonly List<(Window Toast, NotificationKind Kind)> _activeNotifications = new();
    private readonly Dictionary<(string Mac, DateTime Hour, DateTime Day), (long Download, long Upload, DateTime SampleUtc)> _reportUsageBuffer = new();
    private DateTime _lastReportUsageFlushUtc = DateTime.UtcNow;
    private DateTime _lastReportsRefreshUtc = DateTime.MinValue;
    private List<HourlyUsageReportRow> _hourlyUsageReportRows = new();
    private List<ConnectionSessionReportRow> _allSessionReportRows = new();
    private List<EventReportRow> _allEventReportRows = new();
    private List<SiteVisitReportRow> _allSiteVisitReportRows = new();
    private List<QuotaAlertReportRow> _allQuotaAlertReportRows = new();
    private List<UsageByDeviceReportRow> _allUsageByDeviceReportRows = new();
    private List<ConnectionSessionReportRow> _filteredSessionReportRows = new();
    private List<EventReportRow> _filteredEventReportRows = new();
    private List<SiteVisitReportRow> _filteredSiteVisitReportRows = new();
    private List<QuotaAlertReportRow> _filteredQuotaAlertReportRows = new();
    private List<UsageByDeviceReportRow> _filteredUsageByDeviceReportRows = new();
    private List<HourlyUsageReportRow> _filteredHourlyUsageReportRows = new();
    private bool _initializingReportFilters;
    private DateTime _lastWebsiteBlockRefreshUtc = DateTime.MinValue;
    private CancellationTokenSource? _websiteRefresh;
    private readonly GitHubUpdateService _updateService = new();
    private CancellationTokenSource? _releaseCheck;
    private readonly string _updatePreferencesPath = IOPath.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HotspotManager", "update-preferences.json");
    private bool _autoCheckUpdates = true, _autoDownloadUpdates;
    private GitHubUpdateService.ReleaseInfo? _availableUpdate;
    private string? _downloadedUpdatePath;
    private bool _updateCheckInProgress;

    internal sealed class WebsiteBlockRuleDisplayRow
    {
        public long Id { get; init; }
        public string Domain { get; init; } = string.Empty;
        public bool IsEnabled { get; init; }
        public string ResolvedAddresses { get; init; } = "—";
        public string Status { get; init; } = string.Empty;
        public bool Inactive => !Blocking;
        public bool Blocking { get; init; }
        public string RuleStatus => !IsEnabled ? "Disabled" : Blocking ? "Blocked" : "Paused";
        public string ToggleLabel => IsEnabled ? "Disable" : "Enable";
    }

    private readonly Dictionary<long, SessionDelta> _sessionBuffer = new();
    private bool _meterSavePending;

    private sealed class QuotaState
    {
        public PendingReports? PendingReports { get; set; }
        public GroupPolicies Policies { get; set; } = new();
        public decimal TotalQuotaGb { get; set; } = 20m;
        [System.Text.Json.Serialization.JsonIgnore]
        public long TotalUsedBytes { get; set; }
        // Legacy property is retained only to migrate older saved totals once.
        public long LifetimeUsedBytes { get; set; }
        public long MonthlyUsedBytes { get; set; }
        public string UsageMonthKey { get; set; } = "";
        public Dictionary<string, decimal> DeviceQuotas { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DeviceQuotaUnits { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        // Unitless legacy limits were enforced as GB. New devices start in MB.
        internal string UnitFor(string mac) => DeviceQuotaUnits.TryGetValue(mac, out var unit)
            ? (string.Equals(unit,"MB",StringComparison.OrdinalIgnoreCase) ? "MB" : "GB")
            : DeviceQuotas.ContainsKey(mac) ? "GB" : "MB";
        public Dictionary<string, string> DeviceQuotaPeriods { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, long> DeviceQuotaPeriodUsedBytes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DeviceQuotaPeriodKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<int>> DeviceQuotaWarningsShown { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public DeviceCalendarUsage Calendar { get; set; } = new();
        public HashSet<string> ManualResetMonths { get; set; } = new();
        public bool CalendarMigrated { get; set; }
        public string HotspotSessionKey { get; set; } = "";
    }

    private sealed class HomeDailyUsagePoint
    {
        public DateTime Date { get; init; }
        public long DownloadBytes { get; init; }
        public long UploadBytes { get; init; }
        public long TotalBytes => DownloadBytes + UploadBytes;
    }

    private sealed class HomeDeviceTrafficSeries
    {
        public string DeviceName { get; init; } = "";
        public string MacAddress { get; init; } = "";
        public required SolidColorBrush SeriesBrush { get; init; }
        public List<(DateTime Hour, long Bytes)> Points { get; init; } = new();
    }

    private readonly List<HomeDailyUsagePoint> _homeDailyUsagePoints = new();
    private readonly List<HomeDeviceTrafficSeries> _homeDeviceTrafficSeries = new();
    private DateTime _lastHomeChartsRefreshUtc = DateTime.MinValue;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private System.Drawing.Icon? _trayIconImage;
    private bool _reallyClosing;
    private WindowState _lastVisibleWindowState = WindowState.Maximized;
    private bool _exitCleanupCompleted;

    public MainWindow()
    {
        InitializeComponent();
        HomeTool.SetOpen(true, false);
        DevicesTool.SetOpen(true, false);
        SitesTool.SetOpen(true, false);
        GroupSearchTool.SetOpen(true, false);
        ScheduleTool.SetOpen(true, false);
        _visits = new(Dispatcher, 2048, SaveVisits, ex => ManagementStatusText.Message = "DNS history: " + ex.Message);
        _answers = new(Dispatcher, 512, ApplyAnswers, ex => WebsiteBlockStatusText.Message = "DNS: " + ex.Message);
        DevicePickerBehavior.Attach(DevicePicker);
        DevicePicker.ItemsSource = CreateDeviceView(_allDevices, item =>
            ((DeviceRow)item).MatchesSearch(_deviceQuery));
        LoadUpdatePreferences();
        Title = $"RoutePilot v{typeof(MainWindow).Assembly.GetName().Version!.ToString(3)}";
        UpdateCurrentVersionText.Message = $"Installed version: {CurrentAppVersion()}";
        InitializeTrayIcon();
        PreviewKeyDown += (_, key) =>
        {
            if (_exiting) { key.Handled=true; return; }
            if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
            if (key.Key==System.Windows.Input.Key.K) { key.Handled=true; _=OpenSearchAsync(); return; }
            var index = (int)key.Key - (int)System.Windows.Input.Key.D1;
            if (index is <0 or >5) return;
            MainTabControl.SelectedIndex = index;
            key.Handled = true;
        };
        Closing += MainWindow_Closing;
        SourceInitialized += (_, _) => WindowTitleBarTheme.Apply(this);
        AdaptersGrid.ItemsSource = _adapters;
        AdapterSelector.ItemsSource = _adapters;
        TargetAdapterSelector.ItemsSource = _targetAdapters;
        DevicesGrid.ItemsSource = CreateDeviceView(_devices);
        var connectedView = CreateDeviceView(_devices, item => ((DeviceRow)item).MatchesSearch(HomeDeviceSearch.Text.Trim()));
        GroupDeviceRows(HomeConnectedDevicesGrid, connectedView);
        HomeDeviceSearch.TextChanged += (_, _) => connectedView.Refresh();
        var managementView = CreateDeviceView(_allDevices, FilterManagementDevice);
        _allDevicesView = managementView;
        GroupDeviceRows(AllDevicesGrid, managementView);
        try { ReportsTabs.SelectedIndex = 0; } catch { }
        LoadQuotaState();
        EnsureCurrentMonthUsage(saveWhenChanged: true);
        EnsureDeviceQuotaPeriods(saveWhenChanged: true);
        try
        {
            _database.Initialize();
            if (_quotaState.PendingReports is { } pending)
            {
                _database.CommitReports(pending);
                _quotaState.PendingReports = null;
            }
            _databaseReady = true;
            _database.RecoverOpenSessionsAtStartup();
            MigrateCalendarUsage();
            ReconcileMonthlyUsage();
            ReconcileGroups(_quotaState.Policies);
            SaveQuotaState();
            _database.RecordEvent(null, "APPLICATION_STARTED", "RoutePilot started.");
            // Preserve devices already known to the old traffic engine, even if they are offline now.
            foreach (var snapshot in _trafficEngine.Devices)
            {
                if (IsValidUnicastMac(snapshot.DeviceKey)) _database.EnsureHistoricalDevice(snapshot.DeviceKey);
            }
            LoadManagementDeviceRows(new List<DiscoveredClient>());
        }
        catch (Exception ex)
        {
            ManagementStatusText.Message = "Device history database unavailable: " + ex.Message;
            ManagementStatusText.Foreground = ThemeService.Brush("DangerBrush");
        }
        _quotaState.TotalUsedBytes = 0;
        SsidBox.Text = "XLR";
        PasswordBox.Clear();
        LoadEngineSettings();
        ThemeSelector.SelectedIndex = _engineSettings.InterfaceTheme switch { "blue" => 1, "dark" => 2, "redwood" => 3, _ => 0 };
        ApplyTheme();
        ThemeSelector.SelectionChanged += (_, _) =>
        {
            ApplyTheme();
            if(!_applyingAppearance)SaveEngineSettings();
        };
        LanguageSelector.SelectedIndex = _engineSettings.InterfaceLanguage == "ar" ? 1 : 0;
        ApplyLanguage();
        RestoreColumns();
        foreach (var table in ManagedGrids())
        {
            if (table == SiteVisitsReportGrid)
                table.IsVisibleChanged += (_, e) => { if (e.NewValue is true) NewestRequestsFirst(table); };
            else Controls.TableRows.ResetOnLeave(table);
            _layouts[table] = new Controls.TableLayout(table);
        }
        LanguageSelector.SelectionChanged += (_, _) =>
        {
            _engineSettings.InterfaceLanguage = LanguageSelector.SelectedIndex == 1 ? "ar" : "en";
            ApplyLanguage();
            if(!_applyingAppearance)SaveEngineSettings();
        };
        WebsiteFiltersToggle.IsChecked = _engineSettings.WebsiteFiltersEnabled;
        QuicToggle.IsChecked = _engineSettings.ReduceQuicDiscovery;
        SecureDnsToggle.IsChecked = _engineSettings.LimitEncryptedDns;
        AdultSitesToggle.IsChecked = _engineSettings.BlockAdultSites;
        LocalDnsToggle.IsChecked = _engineSettings.LocalDnsEnabled;
        NdpiToggle.IsChecked = _engineSettings.UseNdpi;
        StartOnLogonToggle.IsChecked = _engineSettings.StartOnLogon;
        StartInTrayToggle.IsChecked = _engineSettings.StartInTray;
        SiteIconsToggle.IsChecked=_engineSettings.FetchSiteIcons;
        SiteIcons.Shared.Enable(_engineSettings.FetchSiteIcons);
        RecoverGatewayToggle.IsChecked = _engineSettings.RecoverIcsGateway;
        RestoreRoutingToggle.IsChecked = _engineSettings.RestoreRouting;
        CloseToTrayToggle.IsChecked = _engineSettings.CloseToTray;
        KeepDays.Text = _engineSettings.RetentionDays.ToString();
        Loaded += async (_, _) => await ApplyRetentionAsync(_engineSettings.RetentionDays);
        if (_trafficEngine.AccessLoadFailed)
            Loaded += (_, _) => ManagementStatusText.Message = T("Device approvals could not be loaded at startup. Review access before sharing.",
                "تعذر تحميل صلاحيات الأجهزة عند بدء التشغيل. راجع السماحات قبل المشاركة.");
        else if (_trafficEngine.AccessSaveFailed)
            Loaded += (_, _) => ManagementStatusText.Message = T("Could not back up device access. Check write permissions.",
                "تعذر حفظ نسخة من صلاحيات الأجهزة. راجع أذونات الكتابة.");
        if (_settingsFile.LoadFailed || _quotaFile.LoadFailed || _trafficEngine.LoadFailed)
        {
            _engineSettings.ResumeSharing = false;
            Loaded += (_, _) => RoutingStatusText.Message = T(
                "Saved data could not be loaded. Check files in %LOCALAPPDATA%\\HotspotManager before restarting sharing.",
                "تعذر تحميل البيانات المحفوظة. راجع ملفات %LOCALAPPDATA%\\HotspotManager قبل إعادة تشغيل المشاركة.");
        }
        else Loaded += RestoreSession;
        SsidBox.TextChanged+=(_,_)=>{ _wifiDraft=true; _routeRevision++; RouteEdited(); };
        PasswordBox.PasswordChanged+=(_,_)=>{ _wifiDraft=true; _routeRevision++; RouteEdited(); };
        WifiCompatibility.Click+=(_,_)=>{ _routeRevision++; RouteEdited(); };
        Loaded += (_, _) => { if (_engineSettings.StartInTray && _trayIcon != null) HideToTray(); };
        Loaded += DashboardLoaded;
        Loaded += MainWindow_UpdateLoaded;
        DisplaySessionLimit();
        DeviceQuotaUnitCombo.SelectedIndex = 1;
        _trafficEngine.SetTotalQuota((long)QuotaToBytes(_quotaState.TotalQuotaGb, "GB"), true);
        UpdateMonthlyUsageFooter();
        _quotaTimer.Tick += QuotaTimer_Tick;
        _quotaTimer.Start();
        RefreshRouteState();
        _deviceRefreshTimer.Tick += (_, _) => RefreshDevices_Click(this, new RoutedEventArgs());
        _deviceRefreshTimer.Start();
        RefreshAdapters();
        UpdateHomeDashboard();
        UpdateQuotaStatus("Start the hotspot to enable per-device live metering.");
        UpdateHomeDashboard();
        TrafficEngineStatusText.Message = "Packet meter: OFF";
        _ = RefreshWebsiteBlockRulesAsync();
    }

    private static Version CurrentAppVersion() =>
        typeof(MainWindow).Assembly.GetName().Version is { } version
            ? new Version(version.Major, version.Minor, Math.Max(0, version.Build))
            : new Version(0, 0, 0);

    private void OpenDeveloperLink(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        e.Handled = true;
        if (e.Uri.Scheme != Uri.UriSchemeHttps || e.Uri.Host is not ("github.com" or "www.linkedin.com")) return;
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { ThemedMessageDialog.Show(ex.Message, "RoutePilot", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void SiteIcons_Click(object sender,RoutedEventArgs e)
    {
        bool enabled=SiteIconsToggle.IsChecked==true;
        if (enabled && ThemedMessageDialog.Show(
            T("Fetch icons directly from displayed sites? Their servers and your DNS resolver may see these requests.",
              "جلب الأيقونات مباشرة من المواقع المعروضة؟ قد ترى خوادم المواقع ومحلل DNS هذه الطلبات."),
            T("Site icons","أيقونات المواقع"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)
        { SiteIconsToggle.IsChecked=false;return; }
        SaveDesktopPreferences(CurrentPreferences() with { Icons=enabled });
    }

    private void LoadUpdatePreferences()
    {
        try
        {
            if (File.Exists(_updatePreferencesPath))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(_updatePreferencesPath));
                if (document.RootElement.TryGetProperty("autoCheck", out var value) &&
                    value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    _autoCheckUpdates = value.GetBoolean();
                _autoDownloadUpdates = _autoCheckUpdates && document.RootElement.TryGetProperty("autoDownload",out var download)
                    && download.ValueKind==JsonValueKind.True;
            }
        }
        catch { _autoCheckUpdates = true; }
        AutoUpdateCheckBox.IsChecked = _autoCheckUpdates;
        AutoDownloadCheckBox.IsChecked = _autoDownloadUpdates;
    }

    private void SetUpdatePreferences(bool check, bool download)
    {
        try
        {
            Directory.CreateDirectory(IOPath.GetDirectoryName(_updatePreferencesPath)!);
            var temp = _updatePreferencesPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new { autoCheck = check, autoDownload = download }));
            File.Move(temp, _updatePreferencesPath, true);
            _autoCheckUpdates = check;
            _autoDownloadUpdates = download;
        }
        finally
        {
            AutoUpdateCheckBox.IsChecked = _autoCheckUpdates;
            AutoDownloadCheckBox.IsChecked = _autoDownloadUpdates;
        }
    }

    private void AutoUpdateCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (sender==AutoDownloadCheckBox && AutoDownloadCheckBox.IsChecked==true) AutoUpdateCheckBox.IsChecked=true;
        if (AutoUpdateCheckBox.IsChecked!=true) AutoDownloadCheckBox.IsChecked=false;
        try { SetUpdatePreferences(AutoUpdateCheckBox.IsChecked == true,AutoDownloadCheckBox.IsChecked==true); }
        catch (Exception ex) { Trace.TraceWarning("Could not save update preferences: " + ex.Message); }
    }

    private async void MainWindow_UpdateLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= MainWindow_UpdateLoaded;
        _updateCheckInProgress=true;
        CheckForUpdatesButton.IsEnabled=false;
        try
        {
            if (await GitHubUpdateService.RestorePendingAsync(CurrentAppVersion()) is { } ready)
            {
                ShowVerifiedUpdate(ready.Release,ready.Path);
            }
        }
        catch(Exception ex) { Trace.TraceWarning("Pending installer: "+ex.Message); }
        finally { _updateCheckInProgress=false;CheckForUpdatesButton.IsEnabled=true; }
        if (_autoCheckUpdates && !_exiting) await CheckForUpdatesAsync(silent: true);
    }

    private async void CheckForUpdates_Click(object sender, RoutedEventArgs e) =>
        await CheckForUpdatesAsync(silent: false);

    private async Task CheckForUpdatesAsync(bool silent,bool webCheck=false)
    {
        if (_transfer != null || _updateCheckInProgress) return;
        _updateCheckInProgress = true;
        _updateFailed=false;
        var automatic=false;
        TransferReadout.Visibility=Visibility.Collapsed;
        TransferBadge.Text = "";
        ShowUpdateDetails(null);
        CancelUpdateButton.Visibility = TransferBar.Visibility = Visibility.Collapsed;
        DownloadUpdateButton.Visibility = InstallUpdateButton.Visibility = Visibility.Collapsed;
        _availableUpdate = null;
        InstallUpdateButton.IsEnabled=false;
        CheckForUpdatesButton.IsEnabled = false;
        UpdateStatusText.Message = "Checking GitHub Releases…";
        UpdateStatusText.Foreground = ThemeService.Brush("WarningBrush");
        using var check=new CancellationTokenSource();
        _releaseCheck=check;
        try
        {
            var release = await _updateService.GetLatestReleaseAsync(check.Token);
            if(_exiting) return;
            _checkedForUpdate=true;
            if (_pendingUpdate is { } pending && _downloadedUpdatePath is { } path &&
                (release==null || pending.Version>release.Version ||
                 pending.Version==release.Version && pending.Sha256==release.Sha256))
            {
                ShowVerifiedUpdate(pending,path);
                return;
            }
            if (_pendingUpdate?.Version==release?.Version && release!=null) ClearPending();
            if (release == null || release.Version <= CurrentAppVersion())
            {
                _availableUpdate = null;
                DownloadUpdateButton.Visibility = Visibility.Collapsed;
                InstallUpdateButton.Visibility = Visibility.Collapsed;
                UpdateStatusText.Message = "You are using the latest available version.";
                UpdateStatusText.Foreground = ThemeService.Brush("SuccessBrush");
            }
            else
            {
                _availableUpdate = release;
                automatic=silent && !webCheck && _autoDownloadUpdates && _autoCheckUpdates && !_exiting;
                if (silent && !automatic) ShowNotification(NotificationKind.SoftwareUpdate, "Update available", $"Open About to download RoutePilot {release.Version}.");
                DownloadUpdateButton.Visibility = Visibility.Visible;
                InstallUpdateButton.Visibility = Visibility.Collapsed;
                UpdateStatusText.Message = $"RoutePilot {CurrentAppVersion()} → {release.Version}";
                ShowUpdateDetails(release);
                var partial = GitHubUpdateService.CanResume(release);
                DownloadUpdateButton.Content = UiLanguage.Current[partial ? "ResumeTransfer" : "DownloadUpdate"];
                CancelUpdateButton.Visibility = partial ? Visibility.Visible : Visibility.Collapsed;
                UpdateStatusText.Foreground = ThemeService.Brush("SuccessBrush");
            }
        }
        catch (OperationCanceledException) when(check.IsCancellationRequested) { return; }
        catch (Exception ex)
        {
            _updateFailed=true;
            if (_pendingUpdate is { } cached && _downloadedUpdatePath is { } savedPath)
            {
                ShowVerifiedUpdate(cached,savedPath);
                if (silent) return;
            }
            if(ex is GitHubUpdateService.RateLimitedException limited)
            {
                var time=limited.Retry.ToLocalTime().ToString("g");
                UpdateStatusText.Message=T($"GitHub request limit reached. Try again after {time}.",
                    $"وصلت لحد طلبات GitHub. حاول تاني بعد {time}.");
                UpdateStatusText.Foreground=ThemeService.Brush("WarningBrush");
                return;
            }
            UpdateStatusText.Message = "Could not check GitHub Releases: " + ex.Message;
            UpdateStatusText.Foreground = ThemeService.Brush("DangerBrush");
            if (!silent) ThemedMessageDialog.Show(UpdateStatusText.Message, "Update check failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _releaseCheck=null;
            _updateCheckInProgress = false;
            CheckForUpdatesButton.IsEnabled = true;
            InstallUpdateButton.IsEnabled=true;
            if (_pendingUpdate!=null)
            {
                InstallUpdateButton.Visibility=Visibility.Visible;
                if (_pendingUpdate!=_availableUpdate) TransferBadge.Text=$"✓ {_pendingUpdate.Version}";
            }
        }
        if (automatic && _availableUpdate!=null) await DownloadUpdateAsync();
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is not { } pending || _downloadedUpdatePath is not { } path ||
            _exiting || _transfer!=null || _updateCheckInProgress) return;
        try
        {
            if (!GitHubUpdateService.IsInstallCandidate(pending,path,CurrentAppVersion()))
                throw new InvalidDataException(T("Installer metadata changed. Retry the download.","تغيّرت بيانات المثبّت. أعد التنزيل."));
        }
        catch (Exception ex)
        {
            ClearPending();
            UpdateStatusText.Message = ex.Message;
            DownloadUpdateButton.Visibility = Visibility.Visible;
            return;
        }
        var answer = ThemedMessageDialog.Show(
            T($"Install RoutePilot {pending.Version} now? Sharing will stop and RoutePilot will close. Windows may request administrator approval.",
              $"تثبيت RoutePilot {pending.Version} الآن؟ ستتوقف المشاركة ويُغلق البرنامج. قد يطلب ويندوز موافقة المسؤول."),
            T("Install update","تثبيت التحديث"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes || _exiting) return;
        await ExitCoreAsync(path, pending.Sha256);
    }

    private async Task ShowInstallStageAsync(string message)
    {
        InstallStage.Text = message;
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
    }

    private void CenterAdapterColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        if (e.Column is DataGridTextColumn column)
            column.ElementStyle = (Style)FindResource("CenteredCellTextStyle");
    }

    private void InitializeTrayIcon()
    {
        try
        {
            var iconUri = new Uri("pack://application:,,,/Assets/mobile-hotspot.ico", UriKind.Absolute);
            var resource = System.Windows.Application.GetResourceStream(iconUri);
            if (resource != null)
            {
                using var stream = resource.Stream;
                _trayIconImage = new System.Drawing.Icon(stream);
            }
        }
        catch { }

        // Fall back to the executable icon if the WPF resource cannot be opened.
        if (_trayIconImage == null)
        {
            try
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                    _trayIconImage = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
            }
            catch { }
        }

        if (_trayIconImage == null) return;

        var menu = new System.Windows.Forms.ContextMenuStrip();
        var openItem = new System.Windows.Forms.ToolStripMenuItem("Open RoutePilot");
        openItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ShowFromTray));
        var hideItem = new System.Windows.Forms.ToolStripMenuItem("Hide to tray");
        hideItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(HideToTray));
        var exitItem = new System.Windows.Forms.ToolStripMenuItem("Exit RoutePilot");
        exitItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ExitFromTray));
        menu.Items.Add(openItem);
        menu.Items.Add(hideItem);
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = _trayIconImage,
            Text = "RoutePilot",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => Dispatcher.BeginInvoke(new Action(ShowFromTray));
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!_reallyClosing)
        {
            e.Cancel = true;
            if (_exiting) return;
            if (_engineSettings.CloseToTray && _trayIcon != null) HideToTray();
            else Dispatcher.BeginInvoke(new Action(ExitFromTray));
            return;
        }

        CleanupForExit();
    }

    private void HideToTray()
    {
        ShowInTaskbar = false;
        Hide();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = true;
            if (_engineSettings.AllowsNotification(NotificationKind.Background))
            {
                _trayIcon.BalloonTipTitle = "RoutePilot";
                _trayIcon.BalloonTipText = UiLanguage.Display("The app is still running in the notification area. Choose Exit to stop background monitoring.");
                _trayIcon.ShowBalloonTip(1800);
            }
        }
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState != WindowState.Minimized) _lastVisibleWindowState = WindowState;
    }

    internal void ShowFromTray()
    {
        if (_reallyClosing || _exitCleanupCompleted) return;
        ShowInTaskbar = true;
        if (WindowState == WindowState.Minimized) WindowState = _lastVisibleWindowState;
        if (!IsVisible) Show();
        if (!Activate())
        {
            // Windows may deny foreground activation. Bring the visible window forward without
            // leaving it permanently above other applications.
            var wasTopmost = Topmost;
            Topmost = true;
            Topmost = wasTopmost;
            Activate();
        }
    }

    private void CleanupForExit()
    {
        if (_exitCleanupCompleted) return;
        _exitCleanupCompleted = true;
        _answers.Close(flush: false);
        SaveColumns();
        StopWebsiteObservers();
        _websiteRefresh?.Cancel();

        try { _quotaTimer.Stop(); } catch { }
        try { _deviceRefreshTimer.Stop(); } catch { }
        try
        {
            _trafficMonitor?.Stop();
            CollectTrafficSamples();
        }
        catch (Exception ex) { Trace.TraceError(ex.ToString()); }
        _visits.Close(flush: true);
        try { FlushReportUsageBuffer(); }
        catch (Exception ex) { Trace.TraceError(ex.ToString()); }
        try { _trafficMonitor?.Dispose(); } catch { }
        _trafficMonitor = null;

        try
        {
            if (_databaseReady)
            {
                foreach (var mac in _previousOnlineMacs)
                    _database.RecordEvent(mac, "DEVICE_DISCONNECTED", "Traffic monitoring ended because RoutePilot was closed.");
                _database.CloseAllOpenSessions("APPLICATION_EXIT");
                _database.RecordEvent(null, "APPLICATION_EXIT", "RoutePilot exited.");
            }
        }
        catch { }

        if (_trayIcon != null)
        {
            var menu = _trayIcon.ContextMenuStrip;
            try { _trayIcon.Visible = false; } catch { }
            try { _trayIcon.Dispose(); } catch { }
            try { menu?.Dispose(); } catch { }
            _trayIcon = null;
        }
        try { _trayIconImage?.Dispose(); } catch { }
        _trayIconImage = null;
    }

    private void ApplyTheme()
    {
        _engineSettings.InterfaceTheme = ThemeSelector.SelectedIndex switch { 1 => "blue", 2 => "dark", 3 => "redwood", _ => "mint" };
        ThemeService.Initialize(_engineSettings.InterfaceTheme);
        WindowTitleBarTheme.Apply(this);
    }

    private bool _mirroredColumns;
    private void ApplyLanguage()
    {
        UiLanguage.Current.Select(_engineSettings.InterfaceLanguage);
        ShowUpdateDetails(_availableUpdate);
        FlowDirection = UiLanguage.Current.Direction;
        ShowPolicies();
        if (_trayIcon?.ContextMenuStrip is { } menu)
        {
            menu.RightToLeft = UiLanguage.Current.Arabic ? System.Windows.Forms.RightToLeft.Yes : System.Windows.Forms.RightToLeft.No;
            menu.Items[0].Text = UiLanguage.Display("Open RoutePilot");
            menu.Items[1].Text = UiLanguage.Display("Hide to tray");
            menu.Items[3].Text = UiLanguage.Display("Exit RoutePilot");
        }
        if (ReportDeviceFilterCombo.Items.Count > 0 && ReportDeviceFilterCombo.Items[0] is ComboBoxItem all)
            all.Content = UiLanguage.Display("All devices");
        foreach (var item in ReportValueFilterCombo.Items.OfType<ComboBoxItem>())
            item.Content = UiLanguage.Display(item.Tag is string tag && tag.Length > 0 ? tag : "All values");
        // A mirrored WPF DataGrid can retain a stale horizontal extent when a hidden
        // tab is resized. Keep the scrolling surface LTR and mirror the visual order
        // of columns, preserving user widths, sorting, keys and the source collection.
        foreach (var grid in ManagedGrids())
        {
            grid.FlowDirection = System.Windows.FlowDirection.LeftToRight;
            if (_mirroredColumns != UiLanguage.Current.Arabic)
            {
                var order = grid.Columns.OrderBy(c => c.DisplayIndex).Reverse().ToArray();
                for (int i = 0; i < order.Length; i++) order[i].DisplayIndex = i;
            }
            grid.Items.Refresh();
        }
        _mirroredColumns = UiLanguage.Current.Arabic;
    }

    private void LoadEngineSettings()
    {
        _engineSettings = _settingsFile.Read<EngineSettings>(_engineSettingsPath, settings =>
        {
            if (settings.SiteRules == null || settings.SiteRules.Any(rule => rule == null ||
                    string.IsNullOrWhiteSpace(rule.Domain) || rule.Clients == null || rule.Clients.Any(string.IsNullOrWhiteSpace)) ||
                settings.DeviceBlockGroups == null || settings.WebAccounts == null ||
                settings.WebAccounts.Any(user => user == null || string.IsNullOrEmpty(user.Username) || string.IsNullOrEmpty(user.Credential)))
                throw new InvalidDataException("Invalid saved rules or accounts.");
        });

        ShowUnknownDevices = _engineSettings.ShowUnknownDevices;
        PrimaryDnsBox.Text = _engineSettings.PrimaryDns;
        SecondaryDnsBox.Text = _engineSettings.SecondaryDns;
        RefreshNotificationControls();
    }

    private void RefreshNotificationControls()
    {
        NotificationsToggle.IsChecked = _engineSettings.NotificationsEnabled;
        QuotaNotificationsToggle.IsChecked = _engineSettings.QuotaNotificationsEnabled;
        ConnectionNotificationsToggle.IsChecked = _engineSettings.ConnectionNotificationsEnabled;
        UpdateNotificationsToggle.IsChecked = _engineSettings.UpdateNotificationsEnabled;
        BackgroundNotificationsToggle.IsChecked = _engineSettings.BackgroundNotificationsEnabled;
        NotificationCategories.IsEnabled = _engineSettings.NotificationsEnabled;
    }

    private void NotificationSettings_Click(object sender, RoutedEventArgs e)
    {
        SaveDesktopPreferences(CurrentPreferences() with
        {
            Notifications = NotificationsToggle.IsChecked == true,
            Quota = QuotaNotificationsToggle.IsChecked == true,
            Connections = ConnectionNotificationsToggle.IsChecked == true,
            Updates = UpdateNotificationsToggle.IsChecked == true,
            Background = BackgroundNotificationsToggle.IsChecked == true
        });
    }

    private async void SaveDns_Click(object sender, RoutedEventArgs e)
    {
        var primary = PrimaryDnsBox.Text.Trim();
        var secondary = SecondaryDnsBox.Text.Trim();
        if (!IPAddress.TryParse(primary, out _))
        {
            DnsStatusText.Message = "Enter a valid primary DNS IP address.";
            DnsStatusText.Foreground = ThemeService.Brush("DangerBrush");
            PrimaryDnsBox.BorderBrush = ThemeService.Brush("DangerBrush");
            return;
        }
        if (!string.IsNullOrWhiteSpace(secondary) && !IPAddress.TryParse(secondary, out _))
        {
            DnsStatusText.Message = "Secondary DNS must be a valid IP address or empty.";
            DnsStatusText.Foreground = ThemeService.Brush("DangerBrush");
            SecondaryDnsBox.BorderBrush = ThemeService.Brush("DangerBrush");
            return;
        }
        if (_selectedAdapter is null)
        {
            DnsStatusText.Message = "Select an internet adapter and click 'Use selected source' first.";
            DnsStatusText.Foreground = ThemeService.Brush("DangerBrush");
            return;
        }

        var dnsServers = new[] { primary, secondary }.Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        var alias = _selectedAdapter.Name.Replace("'", "''");
        var addresses = string.Join(", ", dnsServers.Select(x => "'" + x.Replace("'", "''") + "'"));
        var ps = $"$ErrorActionPreference='Stop'; Set-DnsClientServerAddress -InterfaceAlias '{alias}' -ServerAddresses @({addresses}); exit 0";
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(ps));

        try
        {
            DnsStatusText.Message = "Applying DNS to " + _selectedAdapter.Name + "…";
            DnsStatusText.Foreground = ThemeService.Brush("WarningBrush");
            var psi = new ProcessStartInfo
            {
                FileName = IOPath.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            await SystemCommand.ReadAsync(psi, TimeSpan.FromSeconds(30));

            _engineSettings.PrimaryDns = primary;
            _engineSettings.SecondaryDns = secondary;
            SaveEngineSettings();
            DnsStatusText.Message = "DNS applied to " + _selectedAdapter.Name + ". Windows hotspot clients may use the Windows ICS DNS proxy; verify on a client.";
            DnsStatusText.Foreground = ThemeService.Brush("SuccessBrush");
            if (_databaseReady) _database.RecordEvent(null, "DNS_APPLIED", $"DNS servers {string.Join(", ", dnsServers)} applied to adapter '{_selectedAdapter.Name}'. Client propagation is not guaranteed by this action.");
            PrimaryDnsBox.BorderBrush = ThemeService.Brush("EdgeBrush");
            SecondaryDnsBox.BorderBrush = ThemeService.Brush("EdgeBrush");
        }
        catch (Exception ex)
        {
            DnsStatusText.Message = "DNS apply failed: " + ex.Message;
            DnsStatusText.Foreground = ThemeService.Brush("DangerBrush");
        }
    }

    private void RefreshAdapters_Click(object sender, RoutedEventArgs e) => RefreshAdapters();

    private void RefreshAdapters()
    {
        var previousId = (AdapterSelector.SelectedItem as AdapterRow)?.Id;
        var oldTarget = TargetAdapterSelector.SelectedItem as AdapterRow;
        var previousTargetId = oldTarget?.Id;
        var outputWasActive = _ethernetSharingActive || IsWifiHotspotActive();
        _refreshingAdapters = true;
        _suppressTargetModeSync = true;
        try
        {
            _adapters.Clear();
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces().OrderBy(n => n.NetworkInterfaceType).ThenBy(n => n.Name))
            {
                try
                {
                    var stats = nic.GetIPv4Statistics();
                    var properties = nic.GetIPProperties();
                    var preferred = SameAdapterId(nic.Id, _icsTargetAdapterId ?? "") ? _fixedIcsPlan?.Address : null;
                    var ipv4 = properties.UnicastAddresses
                        .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                        .OrderByDescending(a => a.Address.Equals(preferred))
                        .ThenBy(a => a.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                        .FirstOrDefault()?.Address.ToString() ?? "—";
                    var gateway = properties.GatewayAddresses
                        .Select(g => g.Address)
                        .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any))?.ToString() ?? "";
                    _adapters.Add(new AdapterRow
                    {
                        Id = nic.Id,
                        Name = nic.Name,
                        Description = nic.Description,
                        NetworkType = nic.NetworkInterfaceType.ToString(),
                        Status = nic.OperationalStatus.ToString(),
                        IPv4 = ipv4,
                        DhcpEnabled = ipv4 != "—" && properties.GetIPv4Properties().IsDhcpEnabled,
                        DefaultGatewayIPv4 = gateway,
                        ReceivedBytes = stats.BytesReceived,
                        SentBytes = stats.BytesSent
                    });
                }
                catch
                {
                    _adapters.Add(new AdapterRow
                    {
                        Id = nic.Id, Name = nic.Name, Description = nic.Description,
                        NetworkType = nic.NetworkInterfaceType.ToString(), Status = nic.OperationalStatus.ToString(), IPv4 = "—"
                    });
                }
            }
            AdapterCountText.Text = _adapters.Count.ToString();

            // Do not offer Windows Wi-Fi Direct virtual adapters (Local Area Connection* 1/2)
            // as physical output targets. Windows creates/manages those interfaces for its hotspot.
            var eligibleTargets = _adapters.Where(IsSelectableTargetAdapter).ToList();
            _targetAdapters.Clear();
            foreach (var adapter in eligibleTargets) _targetAdapters.Add(adapter);

            var previousSource = previousId != null ? _adapters.FirstOrDefault(a => SameAdapterId(a.Id, previousId)) : null;
            AdapterRow? sourceChoice;
            if (outputWasActive && previousSource != null && previousSource.Status.Equals("Up", StringComparison.OrdinalIgnoreCase))
            {
                sourceChoice = previousSource;
            }
            else if (_sourceSelectionExplicit && previousSource != null && IsUsableInternetSource(previousSource))
            {
                sourceChoice = previousSource;
            }
            else
            {
                // The current Windows Internet Connection Profile wins over an old but still
                // routable adapter selection (for example, Ethernet retained after using ICS).
                sourceChoice = FindPreferredInternetSourceAdapter()
                    ?? (previousSource != null && IsUsableInternetSource(previousSource) ? previousSource : null)
                    ?? _adapters.FirstOrDefault(a => a.Status.Equals("Up", StringComparison.OrdinalIgnoreCase));
            }
            AdapterSelector.SelectedItem = sourceChoice;

            var selectedSource = AdapterSelector.SelectedItem as AdapterRow;
            var previousTarget = previousTargetId != null ? _targetAdapters.FirstOrDefault(a => SameAdapterId(a.Id, previousTargetId)) : null;
            var modeSelected = OutputModeCombo?.SelectedIndex ?? 0;
            AdapterRow? targetChoice = null;
            if (outputWasActive && previousTarget != null)
            {
                targetChoice = previousTarget;
            }
            else if (modeSelected > 0)
            {
                targetChoice = (previousTarget != null && IsEthernetAdapter(previousTarget) ? previousTarget : null)
                    ?? PreferredWiredTarget(selectedSource);
            }
            else
            {
                // For Wi-Fi Hotspot mode, prefer the real physical Wi-Fi adapter—not
                // Microsoft's Wi-Fi Direct virtual interface which often shows Down/169.254.*.
                targetChoice = IsWirelessAdapter(previousTarget) ? previousTarget : _targetAdapters.FirstOrDefault(IsWirelessAdapter);
            }
            TargetAdapterSelector.SelectedItem = targetChoice;
        }
        finally
        {
            _refreshingAdapters = false;
            _suppressTargetModeSync = false;
        }

        if (AdapterSelector.SelectedItem is AdapterRow selected)
        {
            _selectedAdapter = selected;
            AdapterDetailsText.Message = BuildAdapterDetails(selected);
            AdapterStatusText.Text = selected.Name;
            AdapterStatusText.Foreground = IsUsableInternetSource(selected)
                ? ThemeService.Brush("SuccessBrush") : ThemeService.Brush("WarningBrush");
        }
        UpdateRoutingModeControls();
        UpdateHomeDashboard();
        UpdateRoutingSummary();
    }

    private static bool SameAdapterId(string left, string right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
        if (left.Equals(right, StringComparison.OrdinalIgnoreCase)) return true;
        return Guid.TryParse(left, out var leftGuid) && Guid.TryParse(right, out var rightGuid) && leftGuid == rightGuid;
    }

    private static bool IsWifiDirectVirtualAdapter(AdapterRow? adapter)
    {
        if (adapter == null) return false;
        var name = adapter.Name.Trim();
        return adapter.Description.Contains("Wi-Fi Direct Virtual Adapter", StringComparison.OrdinalIgnoreCase)
            || adapter.Description.Contains("Microsoft Wi-Fi Direct", StringComparison.OrdinalIgnoreCase)
            || Regex.IsMatch(name, @"^Local Area Connection\*\s*\d+$", RegexOptions.IgnoreCase)
            || Regex.IsMatch(name, @"^Local Area Connection\*\s*#\d+$", RegexOptions.IgnoreCase);
    }

    private static bool IsSelectableTargetAdapter(AdapterRow adapter) =>
        !adapter.IsBluetooth && !IsWifiDirectVirtualAdapter(adapter) &&
        !adapter.NetworkType.Equals("Loopback", StringComparison.OrdinalIgnoreCase) &&
        !adapter.Name.Equals("Loopback Pseudo-Interface 1", StringComparison.OrdinalIgnoreCase);


    private AdapterRow? PreferredWiredTarget(AdapterRow? source)
    {
        var wired = _targetAdapters.Where(a => IsEthernetAdapter(a) && !SameAdapterId(a.Id, source?.Id ?? ""));
        return wired.OrderByDescending(a => a.Status == "Up").FirstOrDefault();
    }

    private static bool IsEthernetAdapter(AdapterRow? adapter)
    {
        if (adapter == null || adapter.IsBluetooth || IsWifiDirectVirtualAdapter(adapter)) return false;
        return adapter.NetworkType.Equals("Ethernet", StringComparison.OrdinalIgnoreCase) ||
               adapter.Name.Contains("Ethernet", StringComparison.OrdinalIgnoreCase) ||
               adapter.Name.Equals("LAN", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsWirelessAdapter(AdapterRow? adapter)
    {
        // The Wi-Fi Direct virtual adapters also report Wireless80211. Exclude them so
        // the target picker chooses the physical Intel Wi-Fi adapter instead.
        if (adapter == null || adapter.IsBluetooth || IsWifiDirectVirtualAdapter(adapter) || IsEthernetAdapter(adapter)) return false;
        return adapter.NetworkType.Contains("Wireless", StringComparison.OrdinalIgnoreCase) ||
               adapter.Name.Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase) ||
               adapter.Name.Equals("WLAN", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsUsableInternetSource(AdapterRow? adapter) =>
        adapter != null && adapter.Status.Equals("Up", StringComparison.OrdinalIgnoreCase) &&
        adapter.HasDefaultGateway && IPAddress.TryParse(adapter.IPv4, out var address) &&
        address.AddressFamily == AddressFamily.InterNetwork && !address.ToString().StartsWith("169.254.", StringComparison.OrdinalIgnoreCase);

    private AdapterRow? FindPreferredInternetSourceAdapter()
    {
        // Prefer the adapter Windows currently identifies as the Internet connection.
        // Comparing parsed GUIDs avoids differences such as braces around NetworkInterface.Id.
        try
        {
            var profileAdapter = NetworkInformation.GetInternetConnectionProfile()?.NetworkAdapter;
            if (profileAdapter != null)
            {
                var profileId = profileAdapter.NetworkAdapterId;
                var matched = _adapters.FirstOrDefault(a =>
                    Guid.TryParse(a.Id, out var adapterGuid) && adapterGuid == profileId && IsUsableInternetSource(a));
                if (matched != null) return matched;
            }
        }
        catch { }

        // If WinRT cannot identify a profile, prefer a live physical Wi-Fi adapter with a
        // gateway, then other valid upstream adapters. Never prefer Wi-Fi Direct virtual NICs.
        return _adapters.Where(IsUsableInternetSource)
            .OrderByDescending(IsWirelessAdapter)
            .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private static string BuildAdapterDetails(AdapterRow adapter) =>
        $"{adapter.NetworkType} • {adapter.Status} • {adapter.IPv4} • Gateway: {(adapter.HasDefaultGateway ? adapter.DefaultGatewayIPv4 : "none")}";

    private bool IsWifiHotspotActive()
    {
        try
        {
            if (_tetheringManager != null)
                return _tetheringManager.TetheringOperationalState == TetheringOperationalState.On;

            // When the app is reopened, reconstruct the manager from the selected usable source
            // so the UI does not assume the Windows hotspot is off merely because the instance is new.
            var candidate = AdapterSelector?.SelectedItem as AdapterRow ?? _selectedAdapter;
            if (candidate != null && IsUsableInternetSource(candidate))
            {
                _tetheringManager = CreateManagerForAdapter(candidate);
                return _tetheringManager.TetheringOperationalState == TetheringOperationalState.On;
            }
        }
        catch { }

        return HotspotStatusText?.Message.Contains("Windows Hotspot: ON", StringComparison.OrdinalIgnoreCase) == true;
    }

    private void SelectAdapter_Click(object sender, RoutedEventArgs e)
    {
        if (AdapterSelector.SelectedItem is not AdapterRow row)
        {
            AdapterWarningText.Visibility = Visibility.Visible;
            AdapterSelector.BorderBrush = ThemeService.Brush("DangerBrush");
            return;
        }
        if (!IsUsableInternetSource(row))
        {
            var suggested = FindPreferredInternetSourceAdapter();
            if (suggested != null && !suggested.Id.Equals(row.Id, StringComparison.OrdinalIgnoreCase))
            {
                _refreshingAdapters = true;
                try { AdapterSelector.SelectedItem = suggested; }
                finally { _refreshingAdapters = false; }
                _selectedAdapter = suggested;
                AdapterDetailsText.Message = BuildAdapterDetails(suggested);
                AdapterStatusText.Text = suggested.Name;
                AdapterStatusText.Foreground = ThemeService.Brush("SuccessBrush");
                AdapterWarningText.Visibility = Visibility.Visible;
                AdapterWarningText.Message = $"'{row.Name}' has no IPv4 default gateway and may be a local/ICS output adapter. Switched to '{suggested.Name}', which has gateway {suggested.DefaultGatewayIPv4}. Click Set as source to confirm.";
                RoutingStatusText.Message = AdapterWarningText.Message;
                UpdateRoutingSummary();
                UpdateHomeDashboard();
                return;
            }
            AdapterWarningText.Visibility = Visibility.Visible;
            AdapterWarningText.Message = $"'{row.Name}' is not a usable Internet source because it is down, has no IPv4 address, or has no IPv4 default gateway. Choose the adapter connected to the router/upstream network.";
            ThemedMessageDialog.Show(AdapterWarningText.Message, "Adapter is not an Internet source", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _selectedAdapter = row;
        _sourceSelectionExplicit = true;
        _tetheringManager = null;
        AdapterWarningText.Visibility = Visibility.Collapsed;
        AdapterWarningText.Message = "Select an internet adapter above, then click 'Set as source'.";
        AdapterSelector.BorderBrush = ThemeService.Brush("EdgeBrush");
        SelectedAdapterText.Text = row.Name;
        AdapterDetailsText.Message = BuildAdapterDetails(row);
        AdapterStatusText.Text = row.Name;
        AdapterStatusText.Foreground = ThemeService.Brush("SuccessBrush");
        HotspotStatusText.Message = "Internet source selected";
        HotspotStatusText.Foreground = ThemeService.Brush("WarningBrush");
        UpdateHomeDashboard();
        UpdateRoutingSummary();
    }

    private static NetworkOperatorTetheringManager CreateManagerForAdapter(AdapterRow row)
    {
        if (!Guid.TryParse(row.Id, out var selectedId))
            throw new InvalidOperationException("The selected adapter does not expose a Windows network adapter ID.");
        var profile = NetworkInformation.GetConnectionProfiles()
            .FirstOrDefault(p => p.NetworkAdapter != null && p.NetworkAdapter.NetworkAdapterId == selectedId);
        profile ??= NetworkInformation.GetInternetConnectionProfile();
        if (profile?.NetworkAdapter == null || profile.NetworkAdapter.NetworkAdapterId != selectedId)
            throw new InvalidOperationException("No active Windows connection profile matches this adapter.");
        return NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
    }

    private async void RepairDhcp_Click(object sender, RoutedEventArgs e)
    {
        if (HotspotBusy || OutputModeCombo.SelectedIndex != 0 || IsWifiHotspotActive()) return;
        var reviewed=CurrentRouteToken();
        if (ThemedMessageDialog.Show(T(
            "Restart the Windows Internet Connection Sharing service (SharedAccess) to restore DHCP? This can briefly interrupt other virtual networks. Adapter addresses and device quotas will be kept. Start the hotspot after repair.",
            "إعادة تشغيل خدمة مشاركة الإنترنت في ويندوز لاستعادة توزيع العناوين؟ قد تنقطع الشبكات الافتراضية الأخرى مؤقتًا. ستبقى عناوين الكروت والحصص كما هي. شغّل الهوتسبوت بعد الإصلاح."),
            "Wi-Fi DHCP", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (HotspotBusy || !RouteStillReviewed(reviewed)) return;
        await RunRouteChangeAsync(async () =>
        {
            if (!RouteStillReviewed(reviewed) || _ethernetSharingActive || IsWifiHotspotActive() || OutputModeCombo.SelectedIndex != 0) return;
            if (!await RepairWifiServiceAsync() && !_exiting)
                ThemedMessageDialog.Show(RoutingStatusText.Message, "Wi-Fi DHCP", MessageBoxButton.OK, MessageBoxImage.Warning);
        });
    }

    private bool HotspotConfirmedOff()
    {
        try
        {
            return AdapterSelector.SelectedItem is AdapterRow source && IsUsableInternetSource(source) &&
                CreateManagerForAdapter(source).TetheringOperationalState == TetheringOperationalState.Off;
        }
        catch { return false; }
    }

    private async Task<bool> RepairWifiServiceAsync()
    {
        RoutingStatusText.Message = T("Checking Windows sharing…", "جارٍ فحص مشاركة ويندوز…");
        try
        {
            await InternetConnectionSharingService.RepairDhcpAsync();
            RoutingStatusText.Message = T("Windows sharing service started. Start Wi-Fi and reconnect your phone using DHCP.",
                "تم تشغيل خدمة المشاركة. شغّل الهوتسبوت وأعد الاتصال من الهاتف باستخدام DHCP.");
            return true;
        }
        catch (Exception ex)
        {
            RoutingStatusText.Message = ex.Message;
            return false;
        }
        finally { _tetheringManager = null; }
    }

    private async void StartHotspot_Click(object sender, RoutedEventArgs e) =>
        await RunRouteChangeAsync(StartHotspotAsync);

    private async Task StartHotspotAsync()
    {
        if (_ethernetSharingActive)
        {
            RouteNotice("Ethernet sharing is active. Stop Ethernet sharing before starting the Wi-Fi hotspot; Windows ICS and Mobile Hotspot may conflict.", "Output already active", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _selectedAdapter = AdapterSelector.SelectedItem as AdapterRow;
        if (_selectedAdapter == null)
        {
            AdapterWarningText.Visibility = Visibility.Visible;
            RouteNotice("Select the internet source adapter first.", "No source selected", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (OutputModeCombo.SelectedIndex != 0 || IsTargetEthernetSelected())
        {
            RouteNotice("The target adapter is Ethernet, so Wi-Fi Hotspot controls are disabled for this route. Choose a wireless/non-Ethernet target for Wi-Fi Hotspot, or use Ethernet Sharing (ICS) to distribute Internet over the cable.", "Ethernet target selected", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!IsUsableInternetSource(_selectedAdapter))
        {
            var candidate = FindPreferredInternetSourceAdapter();
            var detail = candidate == null
                ? $"The selected source '{_selectedAdapter.Name}' has no IPv4 default gateway (current IP: {_selectedAdapter.IPv4}). No alternative internet adapter with a gateway was found."
                : $"The selected source '{_selectedAdapter.Name}' has no IPv4 default gateway (current IP: {_selectedAdapter.IPv4}). Your likely internet source is '{candidate.Name}' ({candidate.IPv4}, gateway {candidate.DefaultGatewayIPv4}). Select it and click Set as source first.";
            RoutingStatusText.Message = detail;
            RouteNotice(detail, "Invalid Internet source", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _sourceSelectionExplicit = true;
        var ssid = SsidBox.Text.Trim();
        var password = PasswordBox.Password;
        if (string.IsNullOrWhiteSpace(ssid) || ssid.Length > 32)
        {
            RouteNotice("The network name must contain between 1 and 32 characters.", "Invalid network name", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8 || password.Length > 63)
        {
            PasswordWarningText.Visibility = Visibility.Visible;
            return;
        }

        try
        {
            StartHotspotButton.IsEnabled = false;
            StopHotspotButton.IsEnabled = false;
            await ShowRouteStartingAsync();
            HotspotStatusText.Message = "Starting Windows hotspot…";
            HotspotStatusText.Foreground = ThemeService.Brush("WarningBrush");
            _tetheringManager = CreateManagerForAdapter(_selectedAdapter);
            if (_icsSharingService.ActiveWiredOutput(_adapters.Where(IsEthernetAdapter)) is { } wired)
            {
                var message = T($"Windows is still sharing to {wired.Name}. Select Ethernet Sharing with that pair, start and stop it in RoutePilot, then retry Wi-Fi. No adapter was changed.",
                    $"ما زالت مشاركة ويندوز تعمل على {wired.Name}. اختر مشاركة الإيثرنت لنفس الكارتين وشغّلها ثم أوقفها من البرنامج قبل تشغيل الواي فاي. لم تتغير إعدادات الكروت.");
                RoutingStatusText.Message = HotspotStatusText.Message = message;
                RouteNotice(message, "Windows ICS", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var config = _tetheringManager.GetCurrentAccessPointConfiguration();
            if (_tetheringManager.TetheringOperationalState == TetheringOperationalState.On)
            {
                // A crash may leave Windows sharing the saved network. Reattach
                // monitoring without trying to reconfigure an active access point.
                if (config.Ssid != ssid || config.Passphrase != password)
                    throw new InvalidOperationException(T("Another hotspot is active. Stop it in Windows before restoring this route.",
                        "هناك نقطة اتصال مختلفة نشطة. أوقفها في ويندوز قبل استعادة المسار."));
            }
            else
            {
                config.Ssid = ssid;
                config.Passphrase = password;
                if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
                {
                    var band = WifiCompatibility.IsChecked == true ? TetheringWiFiBand.TwoPointFourGigahertz : TetheringWiFiBand.Auto;
                    if (band == TetheringWiFiBand.Auto || await config.IsBandSupportedAsync(band)) config.Band = band;
                    else if (WifiCompatibility.IsChecked == true)
                        throw new InvalidOperationException(T("2.4 GHz is unavailable. Turn off compatibility mode and retry.",
                            "تردد 2.4 جيجاهرتز غير متاح. أوقف وضع التوافق وحاول مجددًا."));
                }
                await _tetheringManager.ConfigureAccessPointAsync(config);
                var result = await _tetheringManager.StartTetheringAsync();

                if (result.Status != TetheringOperationStatus.Success && result.Status != TetheringOperationStatus.AlreadyOn)
                {
                    HotspotStatusText.Message = $"Failed: {result.Status}";
                    RouteNotice($"Windows could not start the hotspot.\nStatus: {result.Status}\n{result.AdditionalErrorMessage}", "Hotspot could not start", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            _managedHotspot = _tetheringManager;
            _quotaState.HotspotSessionKey = Guid.NewGuid().ToString("N");
            EnsureDeviceQuotaPeriods(saveWhenChanged: true);
            _quotaState.TotalUsedBytes = 0;
            _quotaStopRequested = false;
            _trafficEngine.ResetSession();
            _trafficEngine.SetTotalQuota((long)QuotaToBytes(_quotaState.TotalQuotaGb,"GB"),!_ethernetSharingActive);
            SaveQuotaState();
            UpdateQuotaStatus("Windows internet sharing started.");
            if (_databaseReady) _database.RecordEvent(null, "HOTSPOT_STARTED", $"Windows Mobile Hotspot started (SSID: {ssid}).");
            HotspotStatusText.Message = "Windows Hotspot: ON";
            HotspotStatusText.Foreground = ThemeService.Brush("SuccessBrush");

            try
            {
                _trafficMonitor?.Dispose();
                _trafficMonitor = new L2HotspotTrafficMonitor();
                _trafficMonitor.DeviceQuotaReached += TrafficMonitor_DeviceQuotaReached;
                _trafficMonitor.TotalQuotaReached += TrafficMonitor_TotalQuotaReached;
                _trafficMonitor.SiteVisitDetected += TrafficMonitor_SiteVisitDetected;
                AttachAppDns(_trafficMonitor);
                _trafficMonitor.SetTotalQuota((long)QuotaToBytes(_quotaState.TotalQuotaGb, "GB"), true);
                _trafficMonitor.ResetSession();
                PrimeMonitorPolicies(_trafficMonitor);
                await _trafficMonitor.StartWifiAsync();
                SaveRunningRoute();
                RoutingStatusText.Message = $"Wi-Fi Direct • {_trafficMonitor.Status}";
                WifiDhcpStatus.Visibility = Visibility.Visible;
                _ = RefreshWebsiteBlockRulesAsync();
                _lastMeterTick = Stopwatch.GetTimestamp();
                TrafficEngineStatusText.Message = _trafficMonitor.Status;
                TrafficEngineStatusText.Foreground = ThemeService.Brush("SuccessBrush");
            }
            catch (Exception meterError)
            {
                _trafficMonitor?.Dispose();
                _trafficMonitor = null;
                TrafficEngineStatusText.Message = "Packet meter: OFF";
                TrafficEngineStatusText.Foreground = ThemeService.Brush("DangerBrush");
                await StopHotspotInternalAsync("Stopped because device approval could not be enforced.",preserveRoute:true);
                RouteNotice(
                    "The device approval engine could not start. RoutePilot requested that the hotspot stop to prevent unmanaged access. Verify that Windows shows the hotspot is off.\n\n" +
                    meterError.Message + "\n\nRun Scripts\\Diagnose-Npcap.cmd to check DLLs and driver services. " +
                    "If Npcap was just installed, restart Windows, then launch the app as Administrator.",
                    "Traffic engine unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            await RefreshClientsAsync();
            if (_trafficMonitor?.IsRunning == true)
                UpdateQuotaStatus("Traffic monitoring started. Review device usage to confirm traffic is being counted.");
        }
        catch (Exception ex)
        {
            HotspotStatusText.Message = "Hotspot error";
            RouteNotice($"Could not start Windows hotspot.\n\n{ex.Message}", "Hotspot error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            UpdateRoutingModeControls();
            UpdateRoutingSummary();
        }
    }

    private async void StopHotspot_Click(object sender, RoutedEventArgs e) =>
        await RunRouteChangeAsync(StopHotspotAsync);

    private async Task StopHotspotAsync()
    {
        if (_ethernetSharingActive)
        {
            ThemedMessageDialog.Show("Ethernet sharing is active. Use Stop Ethernet sharing in the Output controls panel to stop this route.", "Ethernet sharing is active", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_tetheringManager == null && AdapterSelector.SelectedItem is AdapterRow selected)
        {
            _selectedAdapter = selected;
            try { _tetheringManager = CreateManagerForAdapter(selected); }
            catch (Exception ex)
            {
                ThemedMessageDialog.Show($"Could not access the Windows hotspot manager.\n\n{ex.Message}", "Hotspot error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }
        if (_tetheringManager == null)
        {
            ThemedMessageDialog.Show("Select the internet source adapter first.", "No source selected", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        await StopHotspotInternalAsync("Hotspot stopped.");
    }

    private async Task StopHotspotInternalAsync(string reason,bool preserveRoute=false)
    {
        try
        {
            StopHotspotButton.IsEnabled = false;
            if ((_managedHotspot ?? _tetheringManager) is { } manager)
                await StopWifiAsync(manager);
            _managedHotspot = null;
            if(!preserveRoute) ClearResume();

            _trafficMonitor?.Stop();
            CollectTrafficSamples();
            FlushReportUsageBuffer();
            foreach (var mac in _previousOnlineMacs.ToArray())
            {
                if (_databaseReady)
                {
                    _database.EndDeviceSession(mac, "Hotspot stopped");
                    _database.RecordEvent(mac, "DEVICE_DISCONNECTED", $"Device session ended because the hotspot stopped. Reason: {reason}");
                }
            }
            if (_databaseReady)
            {
                _database.CloseAllOpenSessions(reason);
                _database.RecordEvent(null, "HOTSPOT_STOPPED", reason);
            }
            _trafficMonitor?.Dispose();
            _trafficMonitor = null;
            _ = RefreshWebsiteBlockRulesAsync();
            _conflicts=[];
            _lastDiscoveredClients.Clear();
            _previousOnlineMacs.Clear();
            _devices.Clear();
            LoadManagementDeviceRows(new List<DiscoveredClient>());
            DeviceCountText.Message = "0 devices";
            UpdateHomeDashboard();
            TrafficEngineStatusText.Message = "Packet meter: OFF";
            TrafficEngineStatusText.Foreground = ThemeService.Brush("MutedBrush");
            WifiDhcpStatus.Visibility = Visibility.Collapsed;
            HotspotStatusText.Message = "Windows Hotspot: OFF";
            HotspotStatusText.Foreground = ThemeService.Brush("WarningBrush");
            UpdateQuotaStatus(reason);
        }
        catch (Exception ex)
        {
            RouteNotice($"Could not stop Windows hotspot.\n\n{ex.Message}", "Hotspot error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            UpdateRoutingModeControls();
            UpdateRoutingSummary();
        }
    }

    private int _scanVersion;
    private async void RefreshDevices_Click(object sender, RoutedEventArgs e) => await RefreshClientsAsync();

    private async Task RefreshClientsAsync()
    {
        if (_exiting || _exitCleanupCompleted) return;
        var scan = ++_scanVersion;
        var monitor = _trafficMonitor;
        var revision = _routeRevision;
        bool Stale() => _exiting || _exitCleanupCompleted || scan != _scanVersion ||
            revision != _routeRevision || !ReferenceEquals(monitor, _trafficMonitor);
        try
        {
            var found = await DiscoverConnectedHotspotClientsAsync();
            if (Stale()) return;
            for (var i = 0; i < found.Count; i++)
            {
                var client = found[i];
                if (!string.IsNullOrWhiteSpace(client.DeviceName)) continue;
                var name = _trafficMonitor?.GetClientName(client.MacAddress) ?? LookupClientName(client);
                if (name != null && IsUsableHostName(name)) found[i] = client with { DeviceName = name };
            }
            CheckAddressConflicts(found);
            _lastDiscoveredClients = found.Select(x => new HotspotClientAddresses(x.MacAddress, x.IpAddresses)).ToList();
            var currentMacs = new HashSet<string>(found.Select(c => c.MacAddress), StringComparer.OrdinalIgnoreCase);
            var isInitialDeviceScan = !_hasCompletedInitialDeviceScan;
            var newlyConnected = found
                .Where(client => !_previousOnlineMacs.Contains(client.MacAddress))
                .ToList();

            if (_databaseReady)
            {
                var knownMacs = new HashSet<string>(_database.GetDevices().Select(d => d.MacAddress), StringComparer.OrdinalIgnoreCase);
                foreach (var client in found)
                {
                    var displayIp = client.IpAddresses.FirstOrDefault(ip => IPAddress.TryParse(ip, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetwork)
                        ?? client.IpAddresses.FirstOrDefault() ?? "—";
                    var justConnected = !_previousOnlineMacs.Contains(client.MacAddress);
                    var registryMissing = !knownMacs.Contains(client.MacAddress);
                    _database.UpsertDiscoveredDevice(client.MacAddress, displayIp, client.DeviceName, justConnected || registryMissing);
                    if (justConnected || registryMissing)
                    {
                        _database.StartDeviceSession(client.MacAddress, displayIp);
                        var name = !string.IsNullOrWhiteSpace(client.DeviceName) ? client.DeviceName : client.MacAddress;
                        _database.RecordEvent(client.MacAddress, justConnected ? "DEVICE_CONNECTED" : "DEVICE_REGISTERED_WHILE_CONNECTED", $"{name} is connected. IP: {displayIp}");
                    }
                    knownMacs.Add(client.MacAddress);
                }
                foreach (var mac in _previousOnlineMacs.Where(mac => !currentMacs.Contains(mac)).ToArray())
                {
                    _database.EndDeviceSession(mac, "Disconnected");
                    _database.RecordEvent(mac, "DEVICE_DISCONNECTED", "Device is no longer listed among connected hotspot clients.");
                }
            }

            var savedByMac = _databaseReady
                ? _database.GetDevices().ToDictionary(d => d.MacAddress, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, DeviceRow>(StringComparer.OrdinalIgnoreCase);

            // Notify only for transitions from offline/unknown to online, not every polling refresh.
            // Existing clients found during the first scan become the baseline and do not alert.
            if (!isInitialDeviceScan)
            {
                foreach (var client in newlyConnected)
                {
                    savedByMac.TryGetValue(client.MacAddress, out var saved);
                    var name = !string.IsNullOrWhiteSpace(saved?.UserAlias) ? saved.UserAlias
                        : !string.IsNullOrWhiteSpace(client.DeviceName) ? client.DeviceName
                        : !string.IsNullOrWhiteSpace(saved?.DetectedName) ? saved.DetectedName
                        : "Unknown device";
                    var displayIp = client.IpAddresses.FirstOrDefault(ip => IPAddress.TryParse(ip, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetwork)
                        ?? client.IpAddresses.FirstOrDefault() ?? "—";
                    var approved = _trafficEngine.GetDevice(client.MacAddress) is { } existingDevice && _quotaState.Policies.Resolve(existingDevice).Allowed;
                    ShowNotification(NotificationKind.DeviceConnection, "New device connected", $"{name} connected to your hotspot.\nInternet: {(approved ? "allowed" : "OFF — approval required")} · IP: {displayIp}");
                }
            }

            var connectedRows = new List<DeviceRow>();
            foreach (var client in found)
            {
                var snapshot = EnsureDeviceSnapshot(client.MacAddress);
                var displayIp = client.IpAddresses.FirstOrDefault(ip => IPAddress.TryParse(ip, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetwork)
                    ?? client.IpAddresses.FirstOrDefault() ?? "—";
                savedByMac.TryGetValue(client.MacAddress, out var saved);
                var alias = saved?.UserAlias ?? "";
                var detectedName = !string.IsNullOrWhiteSpace(client.DeviceName) ? client.DeviceName : saved?.DetectedName ?? "";
                connectedRows.Add(new DeviceRow
                {
                    MacAddress = client.MacAddress,
                    IpAddress = displayIp,
                    UserAlias = alias,
                    DetectedName = detectedName,
                    DeviceType = !string.IsNullOrWhiteSpace(alias) ? alias : !string.IsNullOrWhiteSpace(detectedName) ? detectedName : "Unknown",
                    IsOnline = true,
                    FirstSeenUtc = saved?.FirstSeenUtc ?? "",
                    LastSeenUtc = DateTime.UtcNow.ToString("O"),
                    ConnectionCount = saved?.ConnectionCount ?? 1,
                    UsageText = _trafficMonitor?.IsRunning == true ? FormatUsage(snapshot.SessionTotalBytes) : "—",
                    TotalUsageText = FormatUsage(snapshot.LifetimeTotalBytes),
                    DownloadTotalText = FormatUsage(snapshot.LifetimeReceivedBytes),
                    UploadTotalText = FormatUsage(snapshot.LifetimeSentBytes),
                    SpeedText = _trafficMonitor?.IsRunning == true ? FormatSpeed(snapshot.DownloadKbps, snapshot.UploadKbps) : "—",
                    InternetEnabled = _quotaState.Policies.Resolve(snapshot).Allowed,
                    CanControlInternet = _trafficMonitor?.IsRunning == true,
                    QuotaExceeded = snapshot.QuotaExceeded,
                    QuotaText = FormatQuota(snapshot),
                    QuotaPercent = snapshot.QuotaPercent,
                    DownloadLimitMbps = snapshot.DownloadLimitMbps,
                    UploadLimitMbps = snapshot.UploadLimitMbps
                });
            }

            _previousOnlineMacs.Clear();
            foreach (var mac in currentMacs) _previousOnlineMacs.Add(mac);
            _hasCompletedInitialDeviceScan = true;
            foreach (var row in connectedRows)
            {
                UpdateMonthlyRow(row);
                SetOverviewQuota(row, row.QuotaPercent, _quotaState.Policies.For(row.MacAddress));
            }
            ReconcileRows(_devices, connectedRows);
            DeviceCountText.Message = $"{_devices.Count} devices";
            UpdateHomeDashboard();
            HotspotStatusText.ToolTip = _devices.Count == 0
                ? (_ethernetSharingActive
                    ? "No wired clients were found in the target adapter's ARP table. Connect the client and generate traffic, then refresh."
                    : "Windows did not report any connected hotspot clients.")
                : (_ethernetSharingActive
                    ? $"ARP found {_devices.Count} potential wired client(s) on the target adapter."
                    : $"Windows reports {_devices.Count} connected hotspot client(s).");
            SyncMonitorClientsAndPolicies();
            LoadManagementDeviceRows(found);
        }
        catch (Exception ex)
        {
            if (Stale()) return;
            // Keep the last successful client snapshot in memory if a temporary Windows query fails.
            HotspotStatusText.ToolTip = $"Could not refresh connected clients: {ex.Message}";
            ManagementStatusText.Message = $"Refresh failed: {ex.Message}";
        }
    }

    private void MainTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, MainTabControl) || HotspotContentGrid is null || DevicesContentGrid is null || ReportsContentGrid is null || WebsiteBlockingContentGrid is null || AboutContentGrid is null) return;
        var selected = MainTabControl.SelectedIndex;
        HomeContentGrid.Visibility = selected == 0 ? Visibility.Visible : Visibility.Collapsed;
        HotspotContentGrid.Visibility = selected == 1 ? Visibility.Visible : Visibility.Collapsed;
        DevicesContentGrid.Visibility = selected == 2 ? Visibility.Visible : Visibility.Collapsed;
        if (DeviceTabs.SelectedIndex == 3)
            ShowGroupEditor(selected == 2);
        ReportsContentGrid.Visibility = selected == 3 ? Visibility.Visible : Visibility.Collapsed;
        WebsiteBlockingContentGrid.Visibility = selected == 4 ? Visibility.Visible : Visibility.Collapsed;
        AboutContentGrid.Visibility = selected == 5 ? Visibility.Visible : Visibility.Collapsed;
        if (selected == 0) UpdateHomeDashboard(forceChartRefresh: true);
        else if (selected == 2)
        {
            UpdateManagementSummary();
        }
        else if (selected == 3) RefreshReportsData();
        else if (selected == 4) _ = RefreshWebsiteBlockRulesAsync();
    }

    private void GoToRouting_Click(object sender, RoutedEventArgs e) => MainTabControl.SelectedIndex = 1;
    private void GoToDevices_Click(object sender, RoutedEventArgs e) => MainTabControl.SelectedIndex = 2;
    private void GoToReports_Click(object sender, RoutedEventArgs e) => MainTabControl.SelectedIndex = 3;

    private string? _gatewayEditorId;
    private EthernetAddressService.LanPlan? _fixedIcsPlan;
    private bool _loadingGateway;

    private string GatewayFile(AdapterRow row) => IOPath.Combine(IOPath.GetDirectoryName(_engineSettingsPath)!,
        "gateways", Guid.Parse(row.Id).ToString("N") + ".txt");

    private void LoadGatewayEditor(AdapterRow? row, bool wired, bool active)
    {
        if (GatewayEditor == null || GatewayIpBox == null) return;
        GatewayEditor.Visibility = wired ? Visibility.Visible : Visibility.Collapsed;
        GatewayIpBox.IsEnabled = !active && IsEthernetAdapter(row);
        if (!wired) return;
        if (row == null || !IsEthernetAdapter(row))
        {
            if (!_refreshingAdapters)
            {
                _gatewayEditorId = null;
                _loadingGateway = true;
                try { GatewayIpBox.Clear(); } finally { _loadingGateway = false; }
            }
            return;
        }
        if (_gatewayEditorId == row.Id) return;
        _loadingGateway = true;
        try
        {
            _gatewayEditorId = row.Id;
            var file = GatewayFile(row);
            GatewayIpBox.Text = File.Exists(file) ? File.ReadAllText(file).Trim() :
                SameAdapterId(row.Id, _engineSettings.TargetAdapterId ?? "") &&
                !string.IsNullOrWhiteSpace(_engineSettings.GatewayAddress) ? _engineSettings.GatewayAddress :
                EthernetAddressService.IsCandidate(row) && row.IPv4 != "192.168.137.1" ? row.IPv4 : "";
        }
        catch (Exception ex)
        {
            GatewayIpBox.Clear();
            RoutingStatusText.Message = "Cannot read saved gateway: " + ex.Message;
        }
        finally { _loadingGateway = false; }
    }

    private void GatewayIpBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        RouteEdited();
        if (_loadingGateway || _ethernetSharingActive || OutputModeCombo == null || OutputModeCombo.SelectedIndex <= 0) return;
        UpdateRoutingSummary();
    }

    private void SaveGateway(AdapterRow row, string address)
    {
        var ip = string.IsNullOrWhiteSpace(address) ? "" : EthernetAddressService.ParseGateway(address).ToString();
        var path = GatewayFile(row);
        Directory.CreateDirectory(IOPath.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", ip);
        File.Move(path + ".tmp", path, true);
    }

    private void UpdateRoutingSummary()
    {
        if (RoutingTargetDetail == null) return;
        var source = AdapterSelector?.SelectedItem as AdapterRow;
        var target = TargetAdapterSelector?.SelectedItem as AdapterRow;
        var wifi = OutputModeCombo?.SelectedIndex == 0;
        RoutingSourceSummaryText.Message = source == null ? "Not selected" : $"{source.Name} • {source.Status}";
        RoutingSourceAddress.Text = source?.IPv4 ?? "—";
        RoutingSourceDetail.Message = source?.HasDefaultGateway == true
            ? $"Gateway: {source.DefaultGatewayIPv4}" : "No default gateway";
        RoutingTargetSummaryText.Message = wifi ? "Wi-Fi Hotspot" :
            target == null ? "Not selected" : $"{target.Name} • {target.Status}";
        RoutingTargetAddress.Message = wifi ? "Automatic" : target?.IPv4 ?? "—";
        RoutingTargetDetail.Message = wifi ? "Managed by Windows" :
            target == null ? "Choose an adapter" :
            _fixedIcsPlan != null ? "Ethernet ICS • Manual client IP" :
            !_ethernetSharingActive && !string.IsNullOrWhiteSpace(GatewayIpBox?.Text) && GatewayIpBox.Text.Trim() != target.IPv4
                ? $"Pending gateway: {GatewayIpBox.Text.Trim()}" :
            !string.IsNullOrWhiteSpace(GatewayIpBox?.Text) ? "Ethernet ICS • Client gateway" : "Managed by Windows ICS";
        UpdateRoutingModeControls();
    }

    private void OutputModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RouteEdited();
        if (RoutingStatusText == null || OutputModeCombo == null || TargetAdapterSelector == null) return;
        if (!_refreshingAdapters && !_suppressTargetModeSync && !_ethernetSharingActive && !IsWifiHotspotActive())
        {
            var target = TargetAdapterSelector.SelectedItem as AdapterRow;
            if (OutputModeCombo.SelectedIndex == 0 && !IsWirelessAdapter(target))
            {
                _suppressTargetModeSync = true;
                try { TargetAdapterSelector.SelectedItem = _targetAdapters.FirstOrDefault(IsWirelessAdapter); }
                finally { _suppressTargetModeSync = false; }
            }
            else if (OutputModeCombo.SelectedIndex > 0 && !IsEthernetAdapter(target))
            {
                _suppressTargetModeSync = true;
                try { TargetAdapterSelector.SelectedItem = PreferredWiredTarget(AdapterSelector.SelectedItem as AdapterRow); }
                finally { _suppressTargetModeSync = false; }
            }
        }
        RoutingStatusText.Message = OutputModeCombo.SelectedIndex switch
        {
            0 => _ethernetSharingActive
                ? "Stop Ethernet Sharing before starting Wi-Fi Hotspot."
                : IsTargetEthernetSelected()
                    ? "Ethernet target selected. Choose a Wi-Fi adapter or switch to Ethernet Sharing."
                    : "Wi-Fi Hotspot mode is selected.",
            1 => _ethernetSharingActive
                ? "Ethernet Sharing is active. Keep RoutePilot running for device monitoring and quotas."
                : IsTargetEthernetSelected()
                    ? "Select the internet source and Ethernet target, then start sharing."
                    : "Select an Ethernet target to use Ethernet Sharing (ICS).",
            _ => "Choose a routing mode."
        };
        UpdateRoutingModeControls();
        UpdateRoutingSummary();
        UpdateHomeDashboard();
    }

    private void UpdateRoutingModeControls()
    {
        if (EthernetSharingControlsPanel == null || OutputModeCombo == null || WifiHotspotOutputPanel == null) return;

        var wifiHotspotActive = IsWifiHotspotActive();

        var wifiModeSelected = OutputModeCombo.SelectedIndex == 0;
        var wiredModeSelected = OutputModeCombo.SelectedIndex > 0;
        var targetIsEthernet = IsTargetEthernetSelected();
        var outputActive = _ethernetSharingActive || wifiHotspotActive;
        var showEthernetControls = wiredModeSelected || _ethernetSharingActive;
        var selectedSourceForRoute = AdapterSelector.SelectedItem as AdapterRow;
        var selectedTargetForRoute = TargetAdapterSelector.SelectedItem as AdapterRow;
        // Windows manages the Wi-Fi Hotspot virtual target; only the source must be usable in this mode.
        var routePairValid = wifiModeSelected
            ? IsUsableInternetSource(selectedSourceForRoute)
            : selectedSourceForRoute != null && selectedTargetForRoute != null &&
              !selectedSourceForRoute.Id.Equals(selectedTargetForRoute.Id, StringComparison.OrdinalIgnoreCase) &&
              IsUsableInternetSource(selectedSourceForRoute);
        var wiredTargetValid = TargetAdapterSelector.SelectedItem is AdapterRow targetAdapter && IsEthernetAdapter(targetAdapter);
        var hotspotControlsAvailable = wifiModeSelected && !targetIsEthernet && !_ethernetSharingActive;

        EthernetSharingControlsPanel.Visibility = showEthernetControls ? Visibility.Visible : Visibility.Collapsed;
        StartEthernetSharingButton.IsEnabled = wiredModeSelected && wiredTargetValid && routePairValid && !_ethernetSharingActive && !wifiHotspotActive;
        StopEthernetSharingButton.IsEnabled = _ethernetSharingActive;

        // A running output locks selectors. While idle, target selection remains available;
        // choosing Ethernet switches to ICS, and choosing Wi-Fi switches to Windows Hotspot.
        OutputModeCombo.IsEnabled = !outputActive;
        AdapterSelector.IsEnabled = !outputActive;
        TargetAdapterSelector.IsEnabled = !outputActive;
        LoadGatewayEditor(selectedTargetForRoute, wiredModeSelected, outputActive);
        ApplyRoutingSelectionButton.IsEnabled = !outputActive;

        if (HotspotQuotaCard != null)
            HotspotQuotaCard.Visibility = wifiModeSelected && !showEthernetControls ? Visibility.Visible : Visibility.Collapsed;
        WifiHotspotOutputPanel.Visibility = showEthernetControls ? Visibility.Collapsed : Visibility.Visible;
        WifiHotspotOutputPanel.IsEnabled = hotspotControlsAvailable;
        SsidBox.IsEnabled = PasswordBox.IsEnabled = !wifiHotspotActive;
        SaveNetworkButton.IsEnabled = !wifiHotspotActive && !_ethernetSharingActive;
        RepairDhcpButton.IsEnabled = wifiModeSelected && !outputActive;
        WifiCompatibility.IsEnabled = !wifiHotspotActive && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041);
        StartHotspotButton.IsEnabled = hotspotControlsAvailable && !wifiHotspotActive && IsUsableInternetSource(selectedSourceForRoute);
        StopHotspotButton.IsEnabled = !targetIsEthernet && !_ethernetSharingActive && wifiHotspotActive;

        static void StyleStopButton(Button button, bool active)
        {
            button.Background = ThemeService.Brush(active ? "NegativeBrush" : "RaisedBrush");
            button.BorderBrush = ThemeService.Brush(active ? "NegativeBrush" : "EdgeBrush");
            button.Foreground = ThemeService.Brush(active ? "OnRedBrush" : "DisabledBrush");
        }
        StyleStopButton(StopHotspotButton, wifiHotspotActive);
        StyleStopButton(StopEthernetSharingButton, _ethernetSharingActive);

        if (_ethernetSharingActive)
        {
            EthernetSharingStatusText.Message = _fixedIcsPlan != null ? $"Ethernet ICS • Gateway: {_fixedIcsPlan.Address} • Check client Internet access"
                : $"ETHERNET SHARING: ON • {FindAdapterById(_icsSourceAdapterId)?.Name ?? "source"} → {FindAdapterById(_icsTargetAdapterId)?.Name ?? "target"}";
            EthernetSharingStatusText.Foreground = ThemeService.Brush("SuccessBrush");
        }
        else if (wiredModeSelected)
        {
            EthernetSharingStatusText.Message = wifiHotspotActive
                ? "Stop Windows Wi-Fi Hotspot before starting Ethernet sharing."
                : !string.IsNullOrWhiteSpace(GatewayIpBox.Text) && selectedTargetForRoute != null
                    ? !string.IsNullOrWhiteSpace(GatewayIpBox.Text) && GatewayIpBox.Text.Trim() != selectedTargetForRoute.IPv4
                        ? $"Start sharing to set {GatewayIpBox.Text.Trim()} on {selectedTargetForRoute.Name}."
                    : EthernetAddressService.IsCandidate(selectedTargetForRoute)
                        ? $"Client gateway: {selectedTargetForRoute.IPv4} • Use a reachable DNS server on each client."
                        : "Enter a client gateway, then start sharing to configure Ethernet."
                : "ICS is not active. Start sharing to enable the selected source → target route.";
            EthernetSharingStatusText.Foreground = ThemeService.Brush("WarningBrush");
        }

        if (TargetModeHintText != null)
            TargetModeHintText.Message = targetIsEthernet
                ? !string.IsNullOrWhiteSpace(GatewayIpBox.Text)
                    ? "ICS uses Gateway IPv4. Set client addresses and DNS manually. Apply selection saves this address."
                    : "Windows chooses the ICS address automatically. Enter Gateway IPv4 to specify one."
                : wifiModeSelected
                    ? "Windows manages the Wi-Fi Hotspot network."
                    : wiredModeSelected
                        ? "Choose an Ethernet target for Ethernet Sharing (ICS)."
                        : "Select the appropriate output mode for the target adapter.";

        if (wiredModeSelected && !targetIsEthernet && !_ethernetSharingActive)
            EthernetSharingStatusText.Message = "Choose an Ethernet target before starting Ethernet sharing.";
        if (wifiModeSelected && targetIsEthernet && !wifiHotspotActive && !_ethernetSharingActive)
            RoutingStatusText.Message = "Ethernet target selected. Choose a Wi-Fi adapter or switch to Ethernet Sharing.";
    }

    private async void StartEthernetSharing_Click(object sender, RoutedEventArgs e) =>
        await RunRouteChangeAsync(StartEthernetSharingAsync);

    private Task StartEthernetSharingAsync() => StartWiredAsync(null);

    private async Task StartWiredAsync(string? confirmedRoute)
    {
        if (OutputModeCombo.SelectedIndex <= 0)
        {
            RouteNotice("Select a wired mode as the output mode first.", "Select Ethernet output", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var source = AdapterSelector.SelectedItem as AdapterRow;
        var target = TargetAdapterSelector.SelectedItem as AdapterRow;
        if (source == null || target == null)
        {
            RouteNotice("Select both the source adapter (Internet input) and the target adapter (cable/output).", "Select adapters", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (source.Id.Equals(target.Id, StringComparison.OrdinalIgnoreCase))
        {
            RouteNotice("Source and target must be different network adapters.", "Invalid routing pair", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!IsUsableInternetSource(source))
        {
            var candidate = FindPreferredInternetSourceAdapter();
            var suggestion = candidate == null ? "No alternative adapter with an IPv4 default gateway was found." : $"Likely internet source: {candidate.Name} ({candidate.IPv4}, gateway {candidate.DefaultGatewayIPv4}).";
            RouteNotice($"The selected source adapter '{source.Name}' is not a usable upstream source. It must be Up, have an IPv4 address, and have an IPv4 default gateway. The address 192.168.137.1 is commonly assigned to an ICS private/target adapter, not the upstream source.\n\n{suggestion}", "Invalid Internet source", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!IsEthernetAdapter(target))
        {
            RouteNotice($"Wired sharing requires an Ethernet/USB-Ethernet target. The selected target '{target.Name}' is {target.NetworkType}. Choose an Ethernet target or switch the target selection to a Wi-Fi adapter for Windows Hotspot mode.", "Invalid Ethernet target", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_ethernetSharingActive)
        {
            RouteNotice("Ethernet sharing is already active.", "Already active", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // Do not let two Windows sharing engines fight over ICS. If we cannot query the
        // tethering state for the selected profile, stop safely rather than assuming it is off.
        try
        {
            var manager = CreateManagerForAdapter(source);
            if (manager.TetheringOperationalState is TetheringOperationalState.On or TetheringOperationalState.InTransition)
            {
                RouteNotice("Windows Mobile Hotspot is active or changing state. Stop it first, then start Ethernet sharing. Windows ICS is shared system-wide and the two output modes can conflict.", "Stop Wi-Fi hotspot first", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        catch (Exception ex)
        {
            RouteNotice("I couldn't reliably confirm that Windows Mobile Hotspot is off for the selected source. For safety, turn Mobile Hotspot off in Windows, then retry.\n\n" + ex.Message, "Hotspot state unknown", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        LoadGatewayEditor(target, true, false);
        var requestedAddress = GatewayIpBox.Text.Trim();
        EthernetAddressService.LanPlan? plan = null;
        InternetConnectionSharingService.Roles initialRoles;
        try
        {
            if (requestedAddress.Length > 0)
                plan = EthernetAddressService.Plan(source, target, requestedAddress);
            initialRoles = _icsSharingService.InspectPair(source, target);
        }
        catch (Exception ex)
        {
            RoutingStatusText.Message = ex.Message;
            RouteNotice(ex.Message, "Check Ethernet ICS", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var attach = initialRoles == InternetConnectionSharingService.Roles.Pair;
        var details = plan == null
            ? "Gateway IPv4 is blank. Windows will choose the Ethernet address and DHCP range."
            : $"Set {target.Name} to {plan.Address}/{plan.Prefix} after ICS starts? This disables DHCP on the adapter and removes its default gateway. The address stays after stopping.\n\nWindows may briefly use 192.168.137.1 and offer DHCP leases on that subnet. Avoid competing DHCP servers. Set client IP, gateway and DNS manually.";
        if (attach)
        {
            var addressInfo = plan == null ? "Keep the current Windows address."
                : plan.NeedsChange ? details : $"Keep {target.Name} at {plan.Address}/{plan.Prefix}.";
            details = $"Windows already shares this pair. RoutePilot will manage it and stop it on Stop, Exit or monitoring failure.\n\n{addressInfo}";
        }
        else if (initialRoles != InternetConnectionSharingService.Roles.None)
        {
            var missing = initialRoles == InternetConnectionSharingService.Roles.Source
                ? T($"output on {target.Name}", $"المخرج على {target.Name}")
                : T($"source on {source.Name}", $"المصدر على {source.Name}");
            details = T($"Complete Windows ICS by enabling the missing {missing}? RoutePilot will manage both adapters.",
                $"هل تريد استكمال مشاركة ويندوز بتفعيل {missing}؟ سيتولى RoutePilot إدارة الكارتين.") + "\n\n" + details;
        }
        if (confirmedRoute != null && confirmedRoute != WebRoute()) throw new InvalidOperationException("Route changed");
        if (confirmedRoute == null && ThemedMessageDialog.Show($"Enable Ethernet ICS from {source.Name} to {target.Name}?\n\n{details}",
            "Confirm Ethernet sharing", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        _sourceSelectionExplicit = true;
        StartEthernetSharingButton.IsEnabled = false;
        await ShowRouteStartingAsync();
        RoutingStatusText.Message = $"Starting ICS: {source.Name} → {target.Name}…";
        try
        {
            SaveGateway(target, requestedAddress);
            _trafficMonitor?.Dispose();
            _trafficMonitor = new L2HotspotTrafficMonitor();
            _trafficMonitor.PrepareEthernet(target.Id, plan?.Address);
            if (attach && plan is { NeedsChange: false }) CheckFixedIcs(source, target, plan);
            InternetConnectionSharingService.StartResult result;
            try { result = await _icsSharingService.StartAsync(source, target, initialRoles); }
            catch (InternetConnectionSharingService.NotificationFailure failure)
                when (confirmedRoute == null && !_restoringRoute && !_exiting)
            {
                bool CanRepair() => !_exiting && AdapterSelector.SelectedItem is AdapterRow input &&
                    TargetAdapterSelector.SelectedItem is AdapterRow output &&
                    SameAdapterId(input.Id, source.Id) && SameAdapterId(output.Id, target.Id) &&
                    CreateManagerForAdapter(source).TetheringOperationalState == TetheringOperationalState.Off;
                if (!CanRepair() || _icsSharingService.InspectPair(source, target) != initialRoles) throw;

                var prompt = T(
                    $"Windows could not complete sharing from {source.Name} to {target.Name} (0x80040201). Remove any incomplete sharing on this pair, restart Windows Internet Connection Sharing (SharedAccess) and try again? This may interrupt virtual networks. If repair fails, sharing may remain off.",
                    $"تعذرت المشاركة من {source.Name} إلى {target.Name} (0x80040201). هل تريد إزالة المشاركة الناقصة على هذين الكارتين وإعادة تشغيل خدمة ويندوز (SharedAccess) والمحاولة مجددًا؟ قد ينقطع اتصال الشبكات الافتراضية مؤقتًا، وقد تظل المشاركة متوقفة إذا فشل الإصلاح.");
                if (ThemedMessageDialog.Show(prompt, T("Repair Ethernet sharing", "إصلاح مشاركة الإيثرنت"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    _trafficMonitor?.Dispose();
                    _trafficMonitor = null;
                    RoutingStatusText.Message = EthernetSharingStatusText.Message = failure.Message;
                    return;
                }
                RoutingStatusText.Message = T("Repairing Windows sharing…", "جارٍ إصلاح مشاركة ويندوز…");
                await _icsSharingService.RepairConfirmedAsync(source, target, initialRoles, CanRepair);
                result = await _icsSharingService.StartAsync(source, target, InternetConnectionSharingService.Roles.None);
            }
            _fixedIcsPlan = plan;
            _nextGatewayRecovery = 0;
            _icsSourceAdapterId = source.Id;
            _icsTargetAdapterId = target.Id;
            _ethernetSharingActive = true;
            _selectedAdapter = source;
            _tetheringManager = null;
            if (plan != null && plan.RequiresConfiguration(result.WasAlreadyActive))
            {
                RoutingStatusText.Message = $"Waiting for ICS before restoring {plan!.Address}…";
                await Task.Delay(2000);
                if (!_icsSharingService.IsPairEnabled(source, target))
                    throw new InvalidOperationException("Windows did not activate the selected ICS pair.");
                await EthernetAddressService.ConfigureAsync(source, target, plan, () => _icsSharingService.IsPairEnabled(source, target));
                await Task.Delay(1500);
                CheckFixedIcs(source, target, plan);
                RefreshAdapters();
                result = new(result.WasAlreadyActive, $"Ethernet ICS • {source.Name} → {target.Name} • Gateway {plan.Address}");
            }

            if (_databaseReady)
                _database.RecordEvent(null, result.WasAlreadyActive ? "ETHERNET_SHARING_ATTACHED" : "ETHERNET_SHARING_STARTED", result.Message);

            RoutingStatusText.Message = $"Waiting for Windows and Npcap on {target.Name}…";
            _quotaState.HotspotSessionKey = Guid.NewGuid().ToString("N");
            EnsureDeviceQuotaPeriods(saveWhenChanged: true);
            _quotaState.TotalUsedBytes = 0;
            _quotaStopRequested = false;
            _trafficEngine.ResetSession();
            _trafficEngine.SetTotalQuota((long)QuotaToBytes(_quotaState.TotalQuotaGb,"GB"),!_ethernetSharingActive);
            SaveQuotaState();

            try
            {
                _trafficMonitor.DeviceQuotaReached += TrafficMonitor_DeviceQuotaReached;
                _trafficMonitor.TotalQuotaReached += TrafficMonitor_TotalQuotaReached;
                _trafficMonitor.SiteVisitDetected += TrafficMonitor_SiteVisitDetected;
                AttachAppDns(_trafficMonitor);
                _trafficMonitor.SetTotalQuota((long)QuotaToBytes(_quotaState.TotalQuotaGb, "GB"), false);
                _trafficMonitor.ResetSession();
                // Give a newly enabled ICS route time to drop its previous IPv4 lease.
                if (plan == null && !result.WasAlreadyActive) await Task.Delay(1000);
                PrimeMonitorPolicies(_trafficMonitor);
                await _trafficMonitor.StartEthernetAsync();
                if (plan != null) CheckFixedIcs(source, target, plan!);
                else if (!_icsSharingService.IsPairEnabled(source, target))
                    throw new InvalidOperationException("Windows did not activate the selected ICS pair.");
                SaveRunningRoute();
                RefreshAdapters();
                _ = RefreshWebsiteBlockRulesAsync();
                _lastMeterTick = Stopwatch.GetTimestamp();
                TrafficEngineStatusText.Message = _trafficMonitor.Status;
                TrafficEngineStatusText.Foreground = ThemeService.Brush("SuccessBrush");
                HotspotStatusText.Message = "Ethernet Sharing: ON";
                HotspotStatusText.Foreground = ThemeService.Brush("SuccessBrush");
                await RefreshClientsAsync();
                SyncMonitorClientsAndPolicies();
                UpdateQuotaStatus("Ethernet sharing started; verify client traffic and quota enforcement on the wired target.");
            }
            catch (Exception meterError)
            {
                await StopEthernetSharingInternalAsync("Stopped because device approval could not be enforced.",preserveRoute:true);
                var status = _ethernetSharingActive
                    ? "Could not confirm shutdown. Check sharing in Windows."
                    : "Ethernet sharing stopped.";
                RouteNotice(status + "\n\n" + meterError.Message,
                    "Ethernet traffic engine unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            RoutingStatusText.Message = result.Message;
            EthernetSharingStatusText.Message = result.Message;
            EthernetSharingStatusText.Foreground = ThemeService.Brush("SuccessBrush");
            UpdateRoutingModeControls();
            UpdateRoutingSummary();
            UpdateHomeDashboard();
        }
        catch (Exception ex)
        {
            if (_ethernetSharingActive)
                await StopEthernetSharingInternalAsync("Ethernet startup failed.",preserveRoute:true);
            else
            {
                _trafficMonitor?.Dispose();
                _trafficMonitor = null;
            }
            _startingRoute = false;
            ShowRouteState(false, _ethernetSharingActive);
            RoutingStatusText.Message = "Ethernet sharing failed: " + ex.Message;
            EthernetSharingStatusText.Message = RoutingStatusText.Message;
            EthernetSharingStatusText.Foreground = ThemeService.Brush("DangerBrush");
            RouteNotice("Could not start sharing.\n\n" + ex.Message, "Ethernet sharing failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { UpdateRoutingModeControls(); }
    }

    private async void StopEthernetSharing_Click(object sender, RoutedEventArgs e) =>
        await RunRouteChangeAsync(StopEthernetSharingAsync);

    private async Task StopEthernetSharingAsync()
    {
        if (!_ethernetSharingActive)
        {
            ThemedMessageDialog.Show("Ethernet sharing is not active in this session.", "Not active", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var confirm = ThemedMessageDialog.Show(
            "Stop Internet Connection Sharing for the selected source/target pair? The wired client will lose Internet access. Windows may take a few seconds to release the target adapter's private IP settings.",
            "Stop Ethernet sharing", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;
        await StopEthernetSharingInternalAsync("Ethernet sharing stopped by user.");
    }

    private void CheckFixedIcs(AdapterRow source, AdapterRow target, EthernetAddressService.LanPlan plan)
    {
        EthernetAddressService.CheckFixedAddress(plan, EthernetAddressService.Plan(source, target, plan.Address.ToString()));
        if (!_icsSharingService.IsPairEnabled(source, target))
            throw new InvalidOperationException("Windows disabled ICS after the address change. Check the Windows sharing settings.");
    }

    // HNetCfg creates and releases its COM objects on the same STA. During exit or update
    // keep the WPF dispatcher free while Windows disables the sharing pair.
    private static Task<string> StopOnStaThreadAsync(Func<string> stop)
    {
        var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new System.Threading.Thread(() =>
        {
            try { completion.SetResult(stop()); }
            catch (Exception ex) { completion.SetException(ex); }
        }) { IsBackground = true, Name = "RoutePilot ICS shutdown" };
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private async Task<string> StopWiredRouteAsync(bool background = false)
    {
        var source = FindAdapterById(_icsSourceAdapterId);
        var target = FindAdapterById(_icsTargetAdapterId);
        if (source == null || target == null)
            throw new InvalidOperationException("Refresh adapters and reconnect the original ICS pair.");
        var result = await StopOnStaThreadAsync(() => _icsSharingService.Stop(source, target));
        if (_fixedIcsPlan is { } plan)
        {
            if(background) await ShowInstallStageAsync(T("Checking the Ethernet address…","جارٍ مراجعة عنوان الإيثرنت…"));
            _fixedIcsPlan = null;
            await Task.Delay(1200);
            try
            {
                if (_icsSharingService.GetSharingConflict(source, target) == null)
                {
                    var current = await EthernetAddressService.WaitForPlanAsync(
                        () => EthernetAddressService.Plan(source, target, plan.Address.ToString()), Task.Delay);
                    if (current.NeedsChange && current.Index == plan.Index && (current.Prefix == plan.Prefix || current.Prefix == 24) &&
                        NetworkInterface.GetAllNetworkInterfaces().Any(n => SameAdapterId(n.Id, target.Id) &&
                            n.GetIPProperties().UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                                .All(a => a.Address.ToString() == "192.168.137.1" ||
                                    a.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal) && a.PrefixOrigin != PrefixOrigin.Manual)))
                        await EthernetAddressService.ConfigureAsync(source, target, plan, () => _icsSharingService.GetSharingConflict(source, target) == null);
                }
            }
            catch (Exception ex)
            {
                RouteNotice($"ICS stopped. Check {plan.Address} on {target.Name}. " + ex.Message,
                    "Check Ethernet address", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        return result;
    }

    private async Task StopEthernetSharingInternalAsync(string reason,bool preserveRoute=false)
    {
        if (!_ethernetSharingActive) return;
        StopEthernetSharingButton.IsEnabled = false;
        try
        {
            var result = await StopWiredRouteAsync();
            _ethernetSharingActive = false;
            if(!preserveRoute) ClearResume();
            _icsSourceAdapterId = null;
            _icsTargetAdapterId = null;
            _trafficMonitor?.Stop();
            CollectTrafficSamples();
            FlushReportUsageBuffer();
            foreach (var mac in _previousOnlineMacs.ToArray())
            {
                if (_databaseReady)
                {
                    _database.EndDeviceSession(mac, "Ethernet sharing stopped");
                    _database.RecordEvent(mac, "DEVICE_DISCONNECTED", "Device session ended because Ethernet sharing stopped.");
                }
            }
            _trafficMonitor?.Dispose();
            _trafficMonitor = null;
            _ = RefreshWebsiteBlockRulesAsync();
            _previousOnlineMacs.Clear();
            _conflicts=[];
            _lastDiscoveredClients.Clear();
            _devices.Clear();
            LoadManagementDeviceRows(new List<DiscoveredClient>());
            HotspotStatusText.Message = "Ethernet Sharing: OFF";
            HotspotStatusText.Foreground = ThemeService.Brush("WarningBrush");
            TrafficEngineStatusText.Message = "Packet meter: OFF";
            TrafficEngineStatusText.Foreground = ThemeService.Brush("MutedBrush");
            if (_databaseReady)
            {
                _database.CloseAllOpenSessions(reason);
                _database.RecordEvent(null, "ETHERNET_SHARING_STOPPED", reason + " " + result);
            }
            RoutingStatusText.Message = result;
            EthernetSharingStatusText.Message = result;
            EthernetSharingStatusText.Foreground = ThemeService.Brush("WarningBrush");
            DeviceCountText.Message = "0 devices";
            await Task.Delay(600);
            RefreshAdapters();
            UpdateQuotaStatus(reason);
            UpdateRoutingModeControls();
            UpdateRoutingSummary();
            UpdateHomeDashboard();
        }
        catch (Exception ex)
        {
            RoutingStatusText.Message = "Could not stop Ethernet sharing: " + ex.Message;
            EthernetSharingStatusText.Message = RoutingStatusText.Message;
            EthernetSharingStatusText.Foreground = ThemeService.Brush("DangerBrush");
            RouteNotice("Windows could not stop sharing. Its current state may still be active.\n\n" + ex.Message, "Stop Ethernet sharing failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { UpdateRoutingModeControls(); }
    }

    private AdapterRow? FindAdapterById(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : _adapters.FirstOrDefault(a => SameAdapterId(a.Id,id));

    private void ApplyRoutingSelection_Click(object sender, RoutedEventArgs e)
    {
        if (_ethernetSharingActive)
        {
            RoutingStatusText.Message = "Stop Ethernet sharing before changing the source, target, or output mode.";
            return;
        }
        var source = AdapterSelector.SelectedItem as AdapterRow;
        var target = TargetAdapterSelector.SelectedItem as AdapterRow;
        var needsTarget = OutputModeCombo.SelectedIndex != 0;
        if (source == null || (needsTarget && target == null))
        {
            RoutingStatusText.Message = needsTarget ? "Select both a source and target adapter." : "Select an internet source adapter.";
            return;
        }
        if (needsTarget && target != null && source.Id.Equals(target.Id, StringComparison.OrdinalIgnoreCase))
        {
            RoutingStatusText.Message = "Source and target cannot be the same adapter. Choose a different target.";
            return;
        }
        if (OutputModeCombo.SelectedIndex > 0 && !IsEthernetAdapter(target))
        {
            RoutingStatusText.Message = "Wired sharing requires an Ethernet/USB-Ethernet target.";
            return;
        }
        if (OutputModeCombo.SelectedIndex == 0)
        {
            SelectAdapter_Click(sender, e);
            RoutingStatusText.Message = $"Internet source set to {source.Name}.";
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(GatewayIpBox.Text))
            {
                try
                {
                    var plan = EthernetAddressService.Plan(source, target!, GatewayIpBox.Text);
                    SaveGateway(target!, plan.Address.ToString());
                    RoutingStatusText.Message = $"Saved {plan.Address}/{plan.Prefix} for {target!.Name}. Start sharing to apply.";
                }
                catch (Exception ex) { RoutingStatusText.Message = ex.Message; }
                return;
            }
            try { SaveGateway(target!, ""); }
            catch (Exception ex) { RoutingStatusText.Message = ex.Message; return; }
            RoutingStatusText.Message = "Saved automatic Windows ICS addressing.";
        }
        UpdateRoutingSummary();
        UpdateHomeDashboard();
    }

    private void ReportsTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, ReportsTabs) || !ReferenceEquals(e.OriginalSource,ReportsTabs) || ReportExportTypeCombo is null) return;
        // Keep export type aligned with the active report tab; charts default to usage by device.
        var index = ReportsTabs.SelectedIndex;
        if (index >= 0 && index <= 3) ReportExportTypeCombo.SelectedIndex = index;
        else if (index == 4) ReportExportTypeCombo.SelectedIndex = 4;
        ReloadDateSensitiveReportData();
        PopulateReportValueFilter();
        ApplyReportFilters();
    }

    private void RefreshManagementDevices_Click(object sender, RoutedEventArgs e) =>
        RefreshDevices_Click(sender, e);

    private void DeviceSearchBox_TextChanged(object sender, TextChangedEventArgs e) =>
        _allDevicesView?.Refresh();

    private HashSet<string> _previouslyAllowed = new(StringComparer.OrdinalIgnoreCase);

    private void DeviceFilterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox combo || _allDevicesView == null) return;
        if (combo.SelectedItem is ComboBoxItem { Tag: "Review access" } && _databaseReady)
        {
            try { _previouslyAllowed = _database.LastAllowedDevices(); }
            catch (Exception ex) { _previouslyAllowed.Clear(); ManagementStatusText.Message = ex.Message; }
        }
        _allDevicesView.Refresh();
    }

    public static readonly DependencyProperty ShowUnknownDevicesProperty =
        DependencyProperty.Register(nameof(ShowUnknownDevices), typeof(bool), typeof(MainWindow), new PropertyMetadata(true));

    public bool ShowUnknownDevices
    {
        get => (bool)GetValue(ShowUnknownDevicesProperty);
        private set => SetValue(ShowUnknownDevicesProperty, value);
    }

    private void GroupDeviceRows(DataGrid grid, ListCollectionView view)
    {
        var sections = new PropertyGroupDescription(nameof(DeviceRow.IsUnknown));
        sections.SortDescriptions.Add(new(nameof(CollectionViewGroup.Name), ListSortDirection.Ascending));
        view.GroupDescriptions.Add(sections);
        view.IsLiveGrouping = true;
        grid.GroupStyle.Add((GroupStyle)FindResource("DeviceSections"));
        grid.ItemsSource = view;
    }

    private void ToggleUnknown_Click(object sender, RoutedEventArgs e)
    {
        _engineSettings.ShowUnknownDevices = !ShowUnknownDevices;
        try { WriteSettings(); }
        catch (Exception error)
        {
            _engineSettings.ShowUnknownDevices = ShowUnknownDevices;
            ThemedMessageDialog.Show(error.Message, T("Unknown devices","الأجهزة غير المعروفة"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        ShowUnknownDevices = _engineSettings.ShowUnknownDevices;
        if (!ShowUnknownDevices)
        {
            if (AllDevicesGrid.SelectedItem is DeviceRow { IsUnknown: true }) AllDevicesGrid.UnselectAll();
            if (HomeConnectedDevicesGrid.SelectedItem is DeviceRow { IsUnknown: true }) HomeConnectedDevicesGrid.UnselectAll();
        }
    }

    internal static ListCollectionView CreateDeviceView(ObservableCollection<DeviceRow> rows, Predicate<object>? filter = null)
    {
        var view = new ListCollectionView(rows);
        view.SortDescriptions.Add(new(nameof(DeviceRow.IsUnknown), ListSortDirection.Ascending));
        view.SortDescriptions.Add(new(nameof(DeviceRow.DeviceType), ListSortDirection.Ascending));
        view.SortDescriptions.Add(new(nameof(DeviceRow.MacAddress), ListSortDirection.Ascending));
        view.IsLiveSorting = true;
        if (filter != null)
        {
            view.Filter = filter;
            foreach (var property in new[] { nameof(DeviceRow.DeviceType), nameof(DeviceRow.IpAddress),
                nameof(DeviceRow.MacAddress), nameof(DeviceRow.DetectedName), nameof(DeviceRow.UserAlias),
                nameof(DeviceRow.IsOnline), nameof(DeviceRow.InternetEnabled), nameof(DeviceRow.QuotaExceeded) })
                view.LiveFilteringProperties.Add(property);
            view.IsLiveFiltering = true;
        }
        return view;
    }

    internal static void ReconcileRows(ObservableCollection<DeviceRow> rows, IEnumerable<DeviceRow> incoming)
    {
        var stale = rows.ToDictionary(row => row.MacAddress, StringComparer.OrdinalIgnoreCase);
        foreach (var next in incoming)
        {
            if (stale.Remove(next.MacAddress, out var existing)) existing.UpdateFrom(next);
            else rows.Add(next);
        }
        foreach (var row in stale.Values) rows.Remove(row);
    }

    internal static int? OverviewPercent(int? individual, DeviceGroup? group) =>
        individual ?? (group is { Shared: true, AvailableBytes: > 0 }
            ? (int)(100m * Math.Clamp(group.Used, 0, group.AvailableBytes) / group.AvailableBytes) : null);

    internal static void SetOverviewQuota(DeviceRow row, int? individual, DeviceGroup? group)
    {
        row.QuotaPercent = OverviewPercent(individual, group);
        row.UsesGroupQuota = individual == null && row.QuotaPercent != null;
    }

    private bool NeedsAccessReview(DeviceRow device, HashSet<string> history) =>
        !device.InternetEnabled && history.Contains(device.MacAddress)
        && _trafficEngine.GetDevice(device.MacAddress)?.InternetEnabled == false;

    private void UpdateMonthlyRow(DeviceRow row)
    {
        row.MonthlyBytes = _quotaState.Calendar.Monthly.GetValueOrDefault(row.MacAddress);
        row.MonthlyUsageText = FormatUsage(row.MonthlyBytes);
    }

    private bool FilterManagementDevice(object item)
    {
        if (item is not DeviceRow device) return false;
        var search = DeviceSearchBox?.Text?.Trim() ?? string.Empty;
        if (!device.MatchesSearch(search)) return false;

        var filter = (DeviceFilterComboBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "All devices";
        return filter switch
        {
            "Connected" => device.IsOnline,
            "Not connected" => !device.IsOnline,
            "Review access" => NeedsAccessReview(device, _previouslyAllowed),
            "Internet ON" => device.InternetEnabled,
            "Internet OFF" => !device.InternetEnabled,
            "Quota exceeded" => device.QuotaExceeded,
            _ => true
        };
    }

    private void LoadManagementDeviceRows(IReadOnlyList<DiscoveredClient> connectedClients)
    {
        if (!_databaseReady) return;
        var liveByMac = connectedClients.ToDictionary(c => c.MacAddress, StringComparer.OrdinalIgnoreCase);
        var persisted = _database.GetDevices();
        var meterOn = _trafficMonitor?.IsRunning == true;

        foreach (var saved in persisted)
        {
            liveByMac.TryGetValue(saved.MacAddress, out var client);
            var online = client != null;
            if (online)
            {
                saved.IsOnline = true;
                saved.IpAddress = client!.IpAddresses.FirstOrDefault(ip => IPAddress.TryParse(ip, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetwork)
                    ?? client.IpAddresses.FirstOrDefault() ?? saved.IpAddress;
                if (string.IsNullOrWhiteSpace(saved.UserAlias) && !string.IsNullOrWhiteSpace(client.DeviceName))
                    saved.DeviceType = client.DeviceName;
            }
            saved.IsOnline = online;
            var snapshot = EnsureDeviceSnapshot(saved.MacAddress);
            saved.UsageText = online && meterOn ? FormatUsage(snapshot.SessionTotalBytes) : "—";
            saved.TotalUsageText = FormatUsage(snapshot.LifetimeTotalBytes);
            saved.DownloadTotalText = FormatUsage(snapshot.LifetimeReceivedBytes);
            saved.UploadTotalText = FormatUsage(snapshot.LifetimeSentBytes);
            saved.SpeedText = online && meterOn ? FormatSpeed(snapshot.DownloadKbps, snapshot.UploadKbps) : "—";
            SetOverviewQuota(saved, snapshot.QuotaPercent, _quotaState.Policies.For(saved.MacAddress));
            saved.QuotaText = FormatQuotaForDevice(snapshot, saved.MacAddress);
            saved.QuotaExceeded = snapshot.QuotaExceeded;
            saved.InternetEnabled = _quotaState.Policies.Resolve(snapshot).Allowed;
            saved.CanControlInternet = meterOn;
            saved.DownloadLimitMbps = snapshot.DownloadLimitMbps;
            saved.UploadLimitMbps = snapshot.UploadLimitMbps;
            UpdateMonthlyRow(saved);
        }

        ReconcileRows(_allDevices, persisted);
        if (DeviceGroups.IsVisible) ShowPolicies();
        UpdateSelectedDetails();
        UpdateManagementSummary();
    }

    private void UpdateManagementSummary()
    {
        if (ManagementDeviceCountText == null) return;
        var connected = _allDevices.Count(d => d.IsOnline);
        ManagementDeviceCountText.Message = $"{_allDevices.Count} devices • {connected} connected";
    }

    private void UpdateSelectedDetails()
    {
        if (AllDevicesGrid.SelectedItem is not DeviceRow device) return;
        var snapshot = _trafficEngine.GetDevice(device.MacAddress);
        var groupInfo = "";
        if (snapshot!=null && _quotaState.Policies.For(device.MacAddress) is { } group)
        {
            var access=_quotaState.Policies.Resolve(snapshot);
            string Rate(double value) => value==0 ? "∞" : value.ToString("0.##");
            var reason=access.Reason switch {
                "shared"=>T("Shared allowance reached","نفدت الحصة المشتركة"),
                "individual"=>T("Device allowance reached","نفدت حصة الجهاز"),
                "manual"=>T("Device access disabled","دخول الجهاز معطل"),
                _=>T("Allowed by device and group","مسموح به للجهاز والمجموعة")
            };
            groupInfo=$"{group.Name} · {reason} · ↓ {Rate(access.Down)} ↑ {Rate(access.Up)} Mbps • ";
        }
        ManagementDetailsText.Message =
            groupInfo + $"{device.DeviceType} • {device.StatusText} • MAC {device.MacAddress} • First seen: {device.FirstSeenText} • Last seen: {device.LastSeenText} • Connections: {device.ConnectionCount} • Download total: {device.DownloadTotalText} • Upload total: {device.UploadTotalText} • Quota cycle: {GetDeviceQuotaPeriod(device.MacAddress)} ({FormatUsage(_quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(device.MacAddress))} used) • Policy: {(snapshot?.QuotaExceeded == true ? "QUOTA EXCEEDED" : device.InternetEnabled ? "INTERNET ON" : "INTERNET OFF")}";
    }

    private string? _editingMac;
    private (string Down, string Up) SpeedInputs => (ManagementDownloadLimitBox.Text, ManagementUploadLimitBox.Text);
    private (string Amount, int Unit, int Cycle) QuotaInputs =>
        (ManagementDeviceQuotaBox.Text, ManagementDeviceQuotaUnitCombo.SelectedIndex, ManagementQuotaPeriodCombo.SelectedIndex);
    private (string Down, string Up) _savedSpeedInputs;
    private (string Amount, int Unit, int Cycle) _savedQuotaInputs;
    private string? _renamingMac;
    private bool HasDesktopDraft(string mac, string action)
    {
        if (action == "rename") return _renamingMac == mac;
        if (_editingMac != mac) return false;
        return (action == "limits" && SpeedInputs != _savedSpeedInputs) ||
            (action == "quota" && QuotaInputs != _savedQuotaInputs);
    }
    private void DeviceTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AccessColumn == null || DeviceDetailsPanel == null || e.Source != DeviceTabs) return;
        var tab = DeviceTabs.SelectedIndex;
        DeviceToolbar.Visibility = AllDevicesGrid.Visibility = DeviceDetailsPanel.Visibility = VisibleIf(tab != 3);
        GroupHost.Visibility = VisibleIf(tab == 3);
        ShowGroupEditor(tab == 3 && MainTabControl.SelectedIndex == 2);
        DeviceAdminActions.Visibility = AccessColumn.Visibility = VisibleIf(tab == 0);
        QuotaUsageColumn.Visibility = VisibleIf(tab != 2);
        BandwidthControls.Visibility = SpeedColumn.Visibility = LimitColumn.Visibility = VisibleIf(tab == 2);
        QuotaControls.Visibility = QuotaResetControls.Visibility = QuotaColumn.Visibility =
            SessionColumn.Visibility = MonthlyColumn.Visibility = TotalColumn.Visibility = VisibleIf(tab == 1);
        _layouts.GetValueOrDefault(AllDevicesGrid)?.QueueFit();
    }

    private void AllDevicesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AllDevicesGrid.SelectedItem is not DeviceRow device)
        {
            ManagementDetailsText.Message = "Select a device to view its first/last seen dates, connection count, and usage details.";
            if (ResetDeviceSessionButton != null) ResetDeviceSessionButton.IsEnabled = false;
            return;
        }
        if (ResetDeviceSessionButton != null) ResetDeviceSessionButton.IsEnabled = true;
        var snapshot = _trafficEngine.GetDevice(device.MacAddress);
        UpdateSelectedDetails();
        if (string.Equals(_editingMac, device.MacAddress, StringComparison.OrdinalIgnoreCase)) return;
        _editingMac = device.MacAddress;
        LoadQuotaEditor(device);
        LoadSpeedEditor(snapshot);
    }

    // Defaults are editor suggestions only. Opening either UI must never create
    // a limit or change the accounting period of a device without one.
    private (decimal Amount, string Unit, string Period) QuotaEditorValues(string mac)
    {
        if (_quotaState.DeviceQuotas.TryGetValue(mac, out var amount) && amount > 0)
            return (amount, _quotaState.UnitFor(mac), GetDeviceQuotaPeriod(mac));
        if (_trafficEngine.GetDevice(mac) is { QuotaEnabled: true, QuotaBytes: > 0 } saved)
            return (saved.QuotaBytes / 1048576m, "MB", GetDeviceQuotaPeriod(mac));
        return (0m, "GB", "Monthly");
    }

    private void LoadQuotaEditor(DeviceRow device)
    {
        var (amount, unit, period) = QuotaEditorValues(device.MacAddress);
        ManagementDeviceQuotaBox.Text = amount > 0 ? amount.ToString("0.############################",
            System.Globalization.CultureInfo.CurrentCulture) : "50";
        ManagementDeviceQuotaUnitCombo.SelectedIndex = unit == "GB" ? 1 : 0;
        ManagementQuotaPeriodCombo.SelectedIndex = period switch
        {
            "Daily" => 1,
            "Weekly" => 2,
            "Monthly" => 3,
            _ => 0
        };
        _savedQuotaInputs = QuotaInputs;
    }

    private void LoadSpeedEditor(DeviceTrafficSnapshot? snapshot)
    {
        ManagementDownloadLimitBox.Text = (snapshot?.DownloadLimitMbps ?? 0).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
        ManagementUploadLimitBox.Text = (snapshot?.UploadLimitMbps ?? 0).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
        _savedSpeedInputs = SpeedInputs;
    }

    private void DeleteSelectedDevice_Click(object sender, RoutedEventArgs e)
    {
        if (AllDevicesGrid.SelectedItem is not DeviceRow device)
        {
            ManagementStatusText.Message = "Select a device in the Devices table first.";
            return;
        }

        var currentlyConnected = _lastDiscoveredClients.Any(c =>
            c.MacAddress.Equals(device.MacAddress, StringComparison.OrdinalIgnoreCase));
        var message = $"Delete '{device.DeviceType}' ({device.MacAddress}) from the saved device records?\n\n" +
                      "This also removes its saved per-device quota and metering history. Global quota, global lifetime usage, DNS, and hotspot settings will be kept.";
        if (currentlyConnected)
            message += "\n\nThis device is connected right now and may be registered again on the next device scan.";
        message += "\n\nThis action cannot be undone.";

        if (ThemedMessageDialog.Show(message, "Delete selected device", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        try { RemoveSavedDevice(device,currentlyConnected); }
        catch (Exception ex)
        {
            SyncMonitorClientsAndPolicies();
            ManagementStatusText.Message = "Could not delete device: " + ex.Message;
            ThemedMessageDialog.Show("The device record could not be fully deleted.\n\n" + ex.Message,
                "Delete failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RemoveSavedDevice(DeviceRow device,bool currentlyConnected)
    {
        FlushReportUsageBuffer();
        // Revoke approval before deleting the saved record.
        if (_trafficMonitor?.IsRunning == true)
            _trafficMonitor.SetDevicePolicy(device.MacAddress, internetEnabled: false, quotaBytes: 0, quotaEnabled: false);

        _trafficEngine.RemoveDevice(device.MacAddress, () => _database.DeleteDevice(device.MacAddress));
        _deviceEdits.Invalidate(device.MacAddress);
        if (_editingMac == device.MacAddress) _editingMac = null;
        _quotaState.DeviceQuotas.Remove(device.MacAddress);
        _quotaState.DeviceQuotaUnits.Remove(device.MacAddress);
        _quotaState.DeviceQuotaPeriods.Remove(device.MacAddress);
        _quotaState.Calendar.Remove(device.MacAddress);
        _quotaState.Policies.RemoveMember(device.MacAddress);
        ReconcileGroups(_quotaState.Policies);
        foreach (var key in _reportUsageBuffer.Keys.Where(k => string.Equals(k.Mac, device.MacAddress, StringComparison.OrdinalIgnoreCase)).ToArray())
            _reportUsageBuffer.Remove(key);
        _quotaState.DeviceQuotaPeriodUsedBytes.Remove(device.MacAddress);
        _quotaState.DeviceQuotaPeriodKeys.Remove(device.MacAddress);
        _quotaState.DeviceQuotaWarningsShown.Remove(device.MacAddress);
        SaveQuotaState(strict:true);
        SyncMonitorClientsAndPolicies();

        for (var i = _devices.Count - 1; i >= 0; i--)
            if (_devices[i].MacAddress.Equals(device.MacAddress, StringComparison.OrdinalIgnoreCase)) _devices.RemoveAt(i);
        for (var i = _allDevices.Count - 1; i >= 0; i--)
            if (_allDevices[i].MacAddress.Equals(device.MacAddress, StringComparison.OrdinalIgnoreCase)) _allDevices.RemoveAt(i);

        ManagementDetailsText.Message = "Select a device to view its details.";
        ResetDeviceSessionButton.IsEnabled = false;
        ManagementStatusText.Message = currentlyConnected
            ? "Saved record deleted. Because the device is still connected, it may return as a fresh record on the next scan."
            : "Device record and saved per-device data deleted.";
        UpdateManagementSummary();
        UpdateQuotaStatus();
    }

    private void DeleteAllDevices_Click(object sender, RoutedEventArgs e)
    {
        var connectedCount = _lastDiscoveredClients.Count;
        var message = "Delete ALL saved device records?\n\n" +
                      "This removes the device registry, per-device quotas, and per-device metering history. " +
                      "It keeps global quota settings, global lifetime usage, DNS settings, and hotspot configuration.";
        if (connectedCount > 0)
            message += $"\n\nThere are currently {connectedCount} connected device(s). They may be registered again as new records during the next scan.";
        message += "\n\nThis action cannot be undone.";

        if (ThemedMessageDialog.Show(message, "Clear all device records", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        try { RemoveAllSavedDevices(connectedCount); }
        catch (Exception ex)
        {
            SyncMonitorClientsAndPolicies();
            ManagementStatusText.Message = "Could not clear device records: " + ex.Message;
            ThemedMessageDialog.Show("Device records could not be fully cleared.\n\n" + ex.Message,
                "Clear all failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RemoveAllSavedDevices(int connectedCount)
    {
        FlushReportUsageBuffer();
        // Revoke approvals before discarding local policy records.
        if (_trafficMonitor?.IsRunning == true)
        {
            foreach (var snapshot in _trafficEngine.Devices.ToArray())
                _trafficMonitor.SetDevicePolicy(snapshot.DeviceKey, internetEnabled: false, quotaBytes: 0, quotaEnabled: false);
        }

        _trafficEngine.ClearDevices(_database.DeleteAllDevices);
        _editingMac = null;
        _deviceEdits.Retain(Array.Empty<string>());
        _quotaState.DeviceQuotas.Clear();
        _quotaState.DeviceQuotaUnits.Clear();
        _quotaState.DeviceQuotaPeriods.Clear();
        _quotaState.Calendar = new DeviceCalendarUsage { Day = DateTime.Today };
        _reportUsageBuffer.Clear();
        _quotaState.DeviceQuotaPeriodUsedBytes.Clear();
        _quotaState.DeviceQuotaPeriodKeys.Clear();
        _quotaState.Policies.RemoveMember(null);
        ReconcileGroups(_quotaState.Policies);
        _quotaState.DeviceQuotaWarningsShown.Clear();
        SaveQuotaState(strict:true);
        SyncMonitorClientsAndPolicies();

        _allDevices.Clear();
        // Keep the live Hotspot tab intact; active clients can be rediscovered and saved as new records.
        ManagementDetailsText.Message = "Device history cleared. Connected devices may be added again as fresh records.";
        ResetDeviceSessionButton.IsEnabled = false;
        ManagementStatusText.Message = connectedCount > 0
            ? "All saved device records cleared. Connected clients may return on the next scan."
            : "All saved device records, per-device quotas, and per-device metering history cleared.";
        UpdateManagementSummary();
        UpdateDeviceRowsFromEngine();
        UpdateQuotaStatus();
    }

    private void RenameManagementDevice_Click(object sender, RoutedEventArgs e)
    {
        if (AllDevicesGrid.SelectedItem is not DeviceRow device)
        {
            ManagementStatusText.Message = "Select a device first.";
            return;
        }
        var dialog = new RenameDeviceWindow(device.MacAddress, device.UserAlias) { Owner = this };
        _renamingMac = device.MacAddress;
        try { if (dialog.ShowDialog() != true) return; }
        finally { _renamingMac = null; }
        try
        {
            _database.SaveDeviceName(device.MacAddress, dialog.DeviceName);
            _database.RecordEvent(device.MacAddress, "DEVICE_RENAMED", $"Device alias set to '{dialog.DeviceName}'.");
            LoadManagementDeviceRows(_lastDiscoveredClients.Select(c => new DiscoveredClient(c.MacAddress, c.IpAddresses, string.Empty)).ToList());
            RefreshDevices_Click(this, new RoutedEventArgs());
            ManagementStatusText.Message = $"Saved device name for {device.MacAddress}.";
        }
        catch (Exception ex)
        {
            ManagementStatusText.Message = "Could not save device name: " + ex.Message;
        }
    }

    private sealed record DiscoveredClient(string MacAddress, IReadOnlyList<string> IpAddresses, string DeviceName);

    private async Task<List<DiscoveredClient>> DiscoverConnectedHotspotClientsAsync()
    {
        if (_ethernetSharingActive)
            return await DiscoverAdapterNeighborsAsync(_icsTargetAdapterId);

        if (_tetheringManager == null)
        {
            if (_selectedAdapter == null) return new List<DiscoveredClient>();
            _tetheringManager = CreateManagerForAdapter(_selectedAdapter);
        }

        var clients = _tetheringManager.GetTetheringClients();
        var results = new List<DiscoveredClient>();
        foreach (var client in clients)
        {
            var mac = (client.MacAddress ?? string.Empty).Replace('-', ':').ToUpperInvariant();
            if (!IsValidUnicastMac(mac)) continue;
            var ips = new List<string>();
            var deviceName = string.Empty;
            if (client.HostNames != null)
            {
                foreach (var host in client.HostNames)
                {
                    var candidate = (host?.CanonicalName ?? string.Empty).Trim().TrimEnd('.');
                    if (string.IsNullOrWhiteSpace(candidate)) continue;
                    if (IPAddress.TryParse(candidate, out var address) &&
                        (address.AddressFamily == AddressFamily.InterNetwork || address.AddressFamily == AddressFamily.InterNetworkV6))
                    {
                        ips.Add(address.IsIPv4MappedToIPv6 ? address.MapToIPv4().ToString() : address.ToString());
                    }
                    else if (deviceName.Length == 0 && IsUsableHostName(candidate))
                    {
                        // Windows can expose a client's DHCP/host name in HostNames.
                        // The previous code discarded every non-IP value, forcing the UI to show Unknown.
                        deviceName = candidate;
                    }
                }
            }
            results.Add(new DiscoveredClient(mac, ips.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), deviceName));
        }
        if (_trafficMonitor is { IsRunning: true, CaptureAdapterId: { } id } &&
            results.Any(client => !NetworkPolicy.HasIPv4(client.IpAddresses)))
        {
            try
            {
                var neighbors = (await DiscoverAdapterNeighborsAsync(id)).ToDictionary(c => c.MacAddress, StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < results.Count; i++)
                {
                    var client = results[i];
                    if (neighbors.TryGetValue(client.MacAddress, out var neighbor))
                        results[i] = client with { IpAddresses = NetworkPolicy.SupplementIPv4(client.IpAddresses, neighbor.IpAddresses) };
                }
            }
            catch (Exception ex) { Trace.TraceWarning("Hotspot neighbor lookup failed: " + ex.Message); }
        }
        return results.GroupBy(x => x.MacAddress, StringComparer.OrdinalIgnoreCase).Select(g =>
            new DiscoveredClient(g.Key,
                g.SelectMany(c => c.IpAddresses).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                g.Select(c => c.DeviceName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? string.Empty)).ToList();
    }

    private static async Task<List<DiscoveredClient>> DiscoverAdapterNeighborsAsync(string? adapterId)
    {
        if (adapterId == null) return new List<DiscoveredClient>();
        var nic = NetworkInterface.GetAllNetworkInterfaces()
            .FirstOrDefault(n => SameAdapterId(n.Id, adapterId));
        if (nic == null || nic.OperationalStatus != OperationalStatus.Up)
            return new List<DiscoveredClient>();
        var properties = nic.GetIPProperties();
        var addresses = properties.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => (a.Address, a.PrefixLength)).ToArray();
        if (addresses.Length == 0 || properties.GetIPv4Properties() is not { } ipv4) return [];
        var clients = await Task.Run(() => AdapterNeighbors.Read(ipv4.Index, addresses)
            .Where(pair => IsValidUnicastMac(pair.Mac))
            .Select(pair => new DiscoveredClient(pair.Mac, new[] { pair.Ip }, string.Empty)).ToList()).ConfigureAwait(false);
        return clients.GroupBy(c => c.MacAddress, StringComparer.OrdinalIgnoreCase)
            .Select(g => new DiscoveredClient(g.Key, g.SelectMany(c => c.IpAddresses).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), string.Empty))
            .ToList();
    }

    // Static Ethernet clients may never send DHCP. Resolve at most four addresses
    // concurrently, using the result on a later scan only for the same MAC and IP.
    private readonly Dictionary<string, (IPAddress Ip, DateTime Until, string? Name)> _nameCache = new();
    private int _pendingNames;

    private string? LookupClientName(DiscoveredClient client)
    {
        var mac = client.MacAddress;
        var ip = client.IpAddresses.FirstOrDefault(a => IPAddress.TryParse(a, out var parsed) &&
            parsed.AddressFamily == AddressFamily.InterNetwork);
        if (!IPAddress.TryParse(ip, out var address)) return null;
        if (_nameCache.TryGetValue(mac, out var cached) && cached.Ip.Equals(address) && cached.Until > DateTime.UtcNow)
            return cached.Name;
        if (_pendingNames >= 4) return null;
        _nameCache[mac] = (address, DateTime.UtcNow.AddMinutes(2), null);
        _ = ResolveNameAsync(mac, address);
        return null;
    }

    private async Task ResolveNameAsync(string mac, IPAddress address)
    {
        _pendingNames++;
        try
        {
            var entry = await Dns.GetHostEntryAsync(address).WaitAsync(TimeSpan.FromSeconds(4));
            var name = entry.HostName.TrimEnd('.');
            if (_nameCache.TryGetValue(mac, out var current) && current.Ip.Equals(address) &&
                !IPAddress.TryParse(name, out _) && IsUsableHostName(name) && !name.Any(char.IsControl))
                _nameCache[mac] = (address, DateTime.UtcNow.AddMinutes(15), name);
        }
        catch (Exception ex) when (ex is SocketException or TimeoutException or ArgumentException) { }
        finally { _pendingNames--; }
    }

    private static bool IsUsableHostName(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 253) return false;
        if (value.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return false;
        return value.Any(char.IsLetterOrDigit) && !value.Contains(' ');
    }

    private static bool IsValidUnicastMac(string mac)
    {
        var parts = mac.Split(':');
        if (parts.Length != 6 || parts.Any(part => part.Length != 2 ||
            !byte.TryParse(part, System.Globalization.NumberStyles.HexNumber, null, out _))) return false;
        if (!byte.TryParse(parts[0], System.Globalization.NumberStyles.HexNumber, null, out var first)) return false;
        return (first & 1) == 0 && mac != "00:00:00:00:00:00";
    }

    private DeviceTrafficSnapshot EnsureDeviceSnapshot(string mac)
    {
        var snapshot = _trafficEngine.EnsureDevice(mac);

        if (_quotaState.DeviceQuotas.TryGetValue(mac, out var legacyValue))
        {
            var unit = _quotaState.UnitFor(mac);
            var bytes = (long)QuotaToBytes(legacyValue, unit);
            if (snapshot.QuotaBytes != bytes || !snapshot.QuotaEnabled)
                snapshot = _trafficEngine.SetDeviceQuota(mac, bytes, true);
        }
        if (!snapshot.QuotaUsageInitialized)
        {
            var usedBytes = Math.Max(0, _quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(mac));
            _trafficEngine.SetDeviceQuotaUsedBytes(mac, usedBytes);
            snapshot = _trafficEngine.GetDevice(mac)!;
        }
        return snapshot;
    }

    private void SyncMonitorClientsAndPolicies()
    {
        if (_trafficMonitor?.IsRunning != true) return;
        PrimeMonitorPolicies(_trafficMonitor);
        _trafficMonitor.SetClients(_lastDiscoveredClients);
    }

    private void PrimeMonitorPolicies(L2HotspotTrafficMonitor monitor)
    {
        monitor.SyncSharedAllowances(_quotaState.Policies.Groups,_quotaState.Policies.Profiles);
        // Install saved policies before activating new runtimes so approved clients
        // never get a temporary default-off MAC filter during discovery.
        foreach (var snapshot in _trafficEngine.Devices)
        {
            var usedBytes = Math.Max(0, _quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(snapshot.DeviceKey));
            var effective = _quotaState.Policies.Resolve(snapshot);
            // The profile is charged once by the shared bucket. The device only
            // needs its own independent cap when sharing is enabled.
            var pooled=_quotaState.Policies.For(snapshot.DeviceKey)?.ShareSpeed==true;
            monitor.SetDevicePolicy(snapshot.DeviceKey, snapshot.InternetEnabled,
                snapshot.QuotaBytes, snapshot.QuotaEnabled, pooled?snapshot.DownloadLimitMbps:effective.Down,
                pooled?snapshot.UploadLimitMbps:effective.Up, usedBytes);
        }
        monitor.SetTotalQuota((long)QuotaToBytes(_quotaState.TotalQuotaGb, "GB"), monitor.IsWifi);
    }

    private void AdapterSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RouteEdited();
        if (AdapterSelector.SelectedItem is not AdapterRow row) return;
        _selectedAdapter = row;
        _tetheringManager = null;
        AdapterWarningText.Visibility = Visibility.Collapsed;
        AdapterSelector.BorderBrush = ThemeService.Brush("EdgeBrush");
        AdapterStatusText.Text = row.Name;
        AdapterStatusText.Foreground = IsUsableInternetSource(row)
            ? ThemeService.Brush("SuccessBrush") : ThemeService.Brush("WarningBrush");
        AdaptersGrid.SelectedItem = row;
        AdapterDetailsText.Message = BuildAdapterDetails(row);
        if (!IsUsableInternetSource(row))
        {
            AdapterWarningText.Visibility = Visibility.Visible;
            AdapterWarningText.Message = $"This adapter has no IPv4 default gateway (Gateway: {(row.HasDefaultGateway ? row.DefaultGatewayIPv4 : "none")}). For internet sharing, select the adapter connected to your router/upstream network.";
        }
        else
        {
            AdapterWarningText.Visibility = Visibility.Collapsed;
            AdapterWarningText.Message = "Select an internet adapter above, then click 'Set as source'.";
        }
        UpdateRoutingSummary();
        UpdateHomeDashboard();
    }

    private void TargetAdapterSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RouteEdited();
        if (!_refreshingAdapters && !_suppressTargetModeSync && !_ethernetSharingActive && !IsWifiHotspotActive() &&
            TargetAdapterSelector.SelectedItem is AdapterRow target)
        {
            if (IsEthernetAdapter(target))
                OutputModeCombo.SelectedIndex = 1;
            else
                OutputModeCombo.SelectedIndex = 0;
        }
        UpdateRoutingModeControls();
        UpdateRoutingSummary();
        UpdateHomeDashboard();
    }

    private bool IsTargetEthernetSelected() => IsEthernetAdapter(TargetAdapterSelector?.SelectedItem as AdapterRow);

    private bool RouteStillReviewed(Guid reviewed)
    {
        if (!_exiting && reviewed==CurrentRouteToken()) return true;
        RoutingStatusText.Message=T("Routing changed. Review the adapters and try again.",
            "اتغيّرت حالة التوجيه. راجع كروت الشبكة وحاول تاني.");
        return false;
    }

    private async void ResetRouting_Click(object sender, RoutedEventArgs e)
    {
        if (_exiting || _routeGate.CurrentCount==0) return;
        var reviewed=CurrentRouteToken();
        bool wifi=IsWifiHotspotActive();
        var result = ThemedMessageDialog.Show(
            "Reset routing selections to the default Wi-Fi Hotspot mode? If a sharing service is currently active, it will be stopped first. Source selection will return to an adapter with an IPv4 default gateway where available. Existing Windows DNS settings will not be reverted automatically.",
            "Reset routing", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result != MessageBoxResult.Yes || !RouteStillReviewed(reviewed)) return;
        if (wifi!=IsWifiHotspotActive())
        {
            RoutingStatusText.Message=T("Wi-Fi status changed. Review routing again.",
                "اتغيّرت حالة الواي فاي. راجع التوجيه تاني.");
            return;
        }
        await RunRouteChangeAsync(ResetRoutingAsync);
    }

    private async Task ResetRoutingAsync()
    {
        if (!await RouteRecovery.StopForResetAsync(
            ()=>_ethernetSharingActive, IsWifiHotspotActive,
            ()=>StopEthernetSharingInternalAsync("Ethernet sharing stopped by routing reset.",preserveRoute:true),
            ()=>StopHotspotInternalAsync("Wi-Fi hotspot stopped by routing reset.",preserveRoute:true),
            ()=>_exiting)) return;
        await Task.Delay(700);
        if (_exiting || _ethernetSharingActive || IsWifiHotspotActive()) return;
        ClearResume();
        RefreshAdapters();
        var source = FindPreferredInternetSourceAdapter();
        var target = _adapters.FirstOrDefault(IsWirelessAdapter) ?? source ?? _adapters.FirstOrDefault();
        _suppressTargetModeSync = true;
        try
        {
            OutputModeCombo.SelectedIndex = 0;
            if (source != null) AdapterSelector.SelectedItem = source;
            if (target != null) TargetAdapterSelector.SelectedItem = target;
            SsidBox.Text = "XLR";
            PasswordBox.Clear();
            _wifiDraft = false;
        }
        finally { _suppressTargetModeSync = false; }

        _selectedAdapter = source;
        _sourceSelectionExplicit = false;
        _tetheringManager = null;
        if (source != null)
        {
            AdapterDetailsText.Message = BuildAdapterDetails(source);
            AdapterStatusText.Text = source.Name;
            AdapterStatusText.Foreground = IsUsableInternetSource(source)
                ? ThemeService.Brush("SuccessBrush") : ThemeService.Brush("WarningBrush");
        }
        HotspotStatusText.Message = "Ready — hotspot is off";
        HotspotStatusText.Foreground = ThemeService.Brush("WarningBrush");
        RoutingStatusText.Message = "Routing selections reset to Wi-Fi Hotspot. Existing adapter DNS configuration was left unchanged.";
        UpdateRoutingModeControls();
        UpdateRoutingSummary();
        UpdateHomeDashboard();
    }

    private static decimal QuotaToBytes(decimal value, string unit) => value *
        (string.Equals(unit, "MB", StringComparison.OrdinalIgnoreCase) ? 1024m * 1024m : 1024m * 1024m * 1024m);

    private void SetTotalQuota_Click(object sender, RoutedEventArgs e)
    {
        var unit = (TotalQuotaUnitCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "GB";
        try
        {
            if (!decimal.TryParse(TotalQuotaBox.Text, System.Globalization.NumberStyles.AllowDecimalPoint,
                    System.Globalization.CultureInfo.CurrentCulture, out var value)) throw new ArgumentException();
            SaveSessionLimit(SessionLimitBytes(value,unit), false);
        }
        catch (ArgumentException) { QuotaStatusText.Message = T("Enter a valid limit or 0 to disable it.", "اكتب حدًا صالحًا أو صفرًا لإلغائه."); }
        catch { QuotaStatusText.Message = T("Could not apply the session limit.", "تعذر تطبيق حد الجلسة."); }
    }

    private void SetDeviceQuota_Click(object sender, RoutedEventArgs e)
    {
        var managementSelected = MainTabControl.SelectedIndex == 2;
        var device = managementSelected ? AllDevicesGrid.SelectedItem as DeviceRow : DevicesGrid.SelectedItem as DeviceRow;
        if (device == null)
        {
            var message = "Select a device first. Connected and previously connected devices can both be managed from the Devices tab.";
            QuotaStatusText.Message = message;
            ManagementStatusText.Message = message;
            return;
        }
        var valueText = managementSelected ? ManagementDeviceQuotaBox.Text : DeviceQuotaBox.Text;
        var unitCombo = managementSelected ? ManagementDeviceQuotaUnitCombo : DeviceQuotaUnitCombo;
        var unit = (unitCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "GB";
        if (!decimal.TryParse(valueText, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.CurrentCulture, out var value) || value <= 0 || value > 100000000 || QuotaToBytes(value, unit) < 1)
        {
            var message = "Enter a valid device quota greater than zero.";
            QuotaStatusText.Message = message;
            ManagementStatusText.Message = message;
            return;
        }
        var selectedPeriod = managementSelected ? GetSelectedManagementQuotaPeriod() : QuotaEditorValues(device.MacAddress).Period;
        ApplyQuota(device,value,unit,selectedPeriod);
        if (managementSelected) _savedQuotaInputs = QuotaInputs;
        if (managementSelected) LoadManagementDeviceRows(_lastDiscoveredClients.Select(c => new DiscoveredClient(c.MacAddress, c.IpAddresses, string.Empty)).ToList());
    }

    private void ApplyQuota(DeviceRow device,decimal value,string unit,string selectedPeriod)
    {
        CollectTrafficSamples();
        EnsureDeviceQuotaPeriods();
        var mac = device.MacAddress;
        var used = selectedPeriod == "Session" ? EnsureDeviceSnapshot(mac).SessionTotalBytes
            : _quotaState.Calendar.For(selectedPeriod).GetValueOrDefault(mac);
        if (selectedPeriod == GetDeviceQuotaPeriod(mac))
            used = Math.Max(used, _quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(mac));

        var sameAllowance = selectedPeriod == GetDeviceQuotaPeriod(mac) &&
            _quotaState.DeviceQuotas.TryGetValue(mac, out var prior) &&
            QuotaToBytes(prior, _quotaState.UnitFor(mac)) == QuotaToBytes(value, unit);
        _quotaState.DeviceQuotas[mac] = value;
        _quotaState.DeviceQuotaUnits[mac] = unit;
        _quotaState.DeviceQuotaPeriods[mac] = selectedPeriod;
        _quotaState.DeviceQuotaPeriodUsedBytes[mac] = used;
        _quotaState.DeviceQuotaPeriodKeys[mac] = GetQuotaPeriodKey(selectedPeriod, DateTime.Now);
        if (!sameAllowance) _quotaState.DeviceQuotaWarningsShown.Remove(mac);
        _trafficEngine.SetDeviceQuotaUsedBytes(mac, used);
        _trafficEngine.SetDeviceQuota(device.MacAddress, (long)QuotaToBytes(value, unit), true);
        SyncMonitorClientsAndPolicies();
        SaveQuotaState();
        if (_databaseReady) _database.RecordEvent(device.MacAddress, "QUOTA_CHANGED", $"Quota set to {value:0.###} {unit}, cycle {selectedPeriod}.");
        UpdateDeviceRowsFromEngine();
        var status = $"Quota {value:0.###} {unit} saved for {device.DeviceType} ({selectedPeriod}). {FormatUsage(used)} already used." +
            (used >= (long)QuotaToBytes(value, unit) ? " Quota reached. Internet is OFF." : "");
        QuotaStatusText.Message = status;
        ManagementStatusText.Message = status;
    }

    // Older versions started a fresh counter when a quota period was selected.
    // Import recorded traffic once, without adding overlapping counters twice.
    private void MigrateCalendarUsage()
    {
        if (_quotaState.CalendarMigrated) return;
        var today = DateTime.Today;
        var calendar = _quotaState.Calendar;
        calendar.Advance(today);
        foreach (var period in new[] { "Daily", "Weekly", "Monthly" })
        {
            var start = period == "Daily" ? today : period == "Weekly"
                ? DeviceCalendarUsage.Monday(today) : DeviceCalendarUsage.MonthStart(today);
            if (period == "Monthly" && (_quotaState.ManualResetMonths.Contains(GetQuotaPeriodKey(period, start)) ||
                _database.HasMonthlyReset(start))) continue;
            var totals = calendar.For(period);
            var end=period=="Daily"?start.AddDays(1):period=="Weekly"?start.AddDays(7):start.AddMonths(1);
            foreach (var (mac, bytes) in _database.GetDeviceTotalsSince(start,end))
                totals[mac] = Math.Max(bytes, totals.GetValueOrDefault(mac));
            foreach (var mac in _quotaState.DeviceQuotas.Keys.Where(mac => GetDeviceQuotaPeriod(mac) == period))
            {
                var used = Math.Max(totals.GetValueOrDefault(mac), _quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(mac));
                totals[mac] = _quotaState.DeviceQuotaPeriodUsedBytes[mac] = used;
                _trafficEngine.SetDeviceQuotaUsedBytes(mac, used);
            }
        }
        _quotaState.CalendarMigrated = true;
        SaveQuotaState();
    }

    private void EnsureDeviceQuotaPeriodForMac(string mac, DateTime localNow)
    {
        var period = GetDeviceQuotaPeriod(mac);
        var currentKey = GetQuotaPeriodKey(period, localNow);
        if (!_quotaState.DeviceQuotaPeriodKeys.TryGetValue(mac, out var savedKey) || string.IsNullOrWhiteSpace(savedKey))
        {
            _quotaState.DeviceQuotaPeriodKeys[mac] = currentKey;
            if (!_quotaState.DeviceQuotaPeriodUsedBytes.ContainsKey(mac))
                _quotaState.DeviceQuotaPeriodUsedBytes[mac] = 0;
            return;
        }
        if (string.Equals(savedKey, currentKey, StringComparison.Ordinal)) return;

        _quotaState.DeviceQuotaPeriodKeys[mac] = currentKey;
        var restored=period=="Session" ? 0 : _quotaState.Calendar.For(period).GetValueOrDefault(mac);
        _quotaState.DeviceQuotaPeriodUsedBytes[mac] = restored;
        _quotaState.DeviceQuotaWarningsShown.Remove(mac);
        _trafficEngine.SetDeviceQuotaUsedBytes(mac, restored, persist: false);
        _meterSavePending = true;
        _trafficMonitor?.ResetDeviceQuotaUsage(mac, restored);
        if (_databaseReady) _database.RecordEvent(mac, "QUOTA_CYCLE_RESET", $"Automatic {period.ToLowerInvariant()} quota cycle switched from '{savedKey}' to '{currentKey}'.");
    }

    private string GetSelectedManagementQuotaPeriod() =>
        (ManagementQuotaPeriodCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Monthly";

    private string GetDeviceQuotaPeriod(string mac)
    {
        if (!_quotaState.DeviceQuotaPeriods.TryGetValue(mac, out var period)) return "Session";
        return period?.Trim().ToLowerInvariant() switch
        {
            "daily" => "Daily",
            "weekly" => "Weekly",
            "monthly" => "Monthly",
            _ => "Session"
        };
    }

    private string GetQuotaPeriodKey(string period, DateTime localNow)
    {
        return period switch
        {
            "Daily" => localNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            "Weekly" => $"{System.Globalization.ISOWeek.GetYear(localNow):0000}-W{System.Globalization.ISOWeek.GetWeekOfYear(localNow):00}",
            "Monthly" => localNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
            _ => _quotaState.HotspotSessionKey
        };
    }

    /// <summary>Roll daily/weekly/monthly quotas forward and re-arm their WFP policy.</summary>
    private bool EnsureDeviceQuotaPeriods(bool saveWhenChanged = false, DateTime? localTime = null)
    {
        var now = localTime ?? DateTime.Now;
        var changed = _quotaState.Calendar.Advance(now);
        if (_quotaState.Policies.Accrue(now,[]))
        {
            if (_databaseReady) ReconcileGroups(_quotaState.Policies, now);
            changed=true;
        }
        var macs = _quotaState.DeviceQuotas.Keys
            .Concat(_quotaState.DeviceQuotaPeriods.Keys)
            .Concat(_quotaState.DeviceQuotaPeriodUsedBytes.Keys)
            .Concat(_quotaState.DeviceQuotaPeriodKeys.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (var mac in macs)
        {
            var beforeKey = _quotaState.DeviceQuotaPeriodKeys.GetValueOrDefault(mac, "");
            var beforeUsed = _quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(mac, -1);
            EnsureDeviceQuotaPeriodForMac(mac, now);
            var afterKey = _quotaState.DeviceQuotaPeriodKeys.GetValueOrDefault(mac, "");
            var afterUsed = _quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(mac, -1);
            if (!string.Equals(beforeKey, afterKey, StringComparison.Ordinal) || beforeUsed != afterUsed)
                changed = true;
        }
        if (changed && saveWhenChanged) SaveQuotaState();
        return changed;
    }

    private void ResetDeviceSession_Click(object sender, RoutedEventArgs e)
    {
        if (AllDevicesGrid.SelectedItem is not DeviceRow device)
        {
            ManagementStatusText.Message = "Select a device first.";
            return;
        }

        if (_trafficMonitor?.IsRunning == true)
        {
            CollectTrafficSamples();
            CheckDeviceQuotaWarnings();
        }
        var used = _quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(device.MacAddress);
        var period = GetDeviceQuotaPeriod(device.MacAddress);
        var answer = ThemedMessageDialog.Show(
            $"Reset session usage for '{device.DeviceType}'?\n\n" +
            $"Current cycle usage: {FormatUsage(used)} ({period}).\n" +
            "Only session usage is reset. Daily, weekly and monthly usage is preserved. " +
            "Other devices and the global hotspot quota are not changed.",
            "Reset device session", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        ResetClientSession(device);
    }

    private void ResetClientSession(DeviceRow device, bool selectDevice = true)
    {
        var period = GetDeviceQuotaPeriod(device.MacAddress);
        CollectTrafficSamples();
        var resetQuota = period == "Session";
        if (resetQuota)
        {
            _quotaState.DeviceQuotaPeriodUsedBytes[device.MacAddress] = 0;
            _quotaState.DeviceQuotaWarningsShown.Remove(device.MacAddress);
        }
        _deviceEdits.Invalidate(device.MacAddress);
        _trafficEngine.ResetDeviceSession(device.MacAddress, resetQuota);
        _trafficMonitor?.ResetDeviceUsageCounters(device.MacAddress, resetQuota);
        SaveQuotaState();
        if (_databaseReady) _database.RecordEvent(device.MacAddress, "DEVICE_SESSION_RESET", $"Session reset by user. Quota cycle: {period}.");
        SyncMonitorClientsAndPolicies();
        UpdateDeviceRowsFromEngine();
        ManagementStatusText.Message = $"Session reset for {device.DeviceType}. Calendar usage is unchanged.";
        QuotaStatusText.Message = ManagementStatusText.Message;
        LoadManagementDeviceRows(_lastDiscoveredClients.Select(c => new DiscoveredClient(c.MacAddress, c.IpAddresses, string.Empty)).ToList());
        if (selectDevice) AllDevicesGrid.SelectedItem = _allDevices.FirstOrDefault(d => d.MacAddress.Equals(device.MacAddress, StringComparison.OrdinalIgnoreCase));
    }

    private void ApplyDeviceBandwidth_Click(object sender, RoutedEventArgs e)
    {
        if (AllDevicesGrid.SelectedItem is not DeviceRow device)
        {
            ManagementStatusText.Message = "Select a device in the Devices tab first.";
            return;
        }

        if (!NetworkPolicy.TryRate(ManagementDownloadLimitBox.Text, out var download) ||
            !NetworkPolicy.TryRate(ManagementUploadLimitBox.Text, out var upload))
        {
            ManagementStatusText.Message = "Enter 0.01–10000 Mbps or 0 for unlimited.";
            return;
        }

        try
        {
            _ = EnsureDeviceSnapshot(device.MacAddress);
            _trafficEngine.SetDeviceBandwidth(device.MacAddress, (double)download, (double)upload);
            _savedSpeedInputs = SpeedInputs;
            if (_databaseReady) _database.RecordEvent(device.MacAddress, "BANDWIDTH_CHANGED", $"Download limit: {download:0.##} Mbps; upload limit: {upload:0.##} Mbps.");
            SyncMonitorClientsAndPolicies();
            UpdateDeviceRowsFromEngine();
            var downloadText = download == 0 ? "Unlimited" : $"{download:0.##} Mbps";
            var uploadText = upload == 0 ? "Unlimited" : $"{upload:0.##} Mbps";
            ManagementStatusText.Message = $"Bandwidth saved for {device.DeviceType}: download {downloadText}, upload {uploadText}." +
                (_trafficMonitor?.EnforcementError is string failure ? " Filter error: " + failure :
                _trafficMonitor?.IsRunning == true && device.IsOnline ? " Monitor active." : " Pending connection and monitoring.");
        }
        catch (Exception ex)
        {
            ManagementStatusText.Message = "Could not set device bandwidth: " + ex.Message;
        }
    }

    private void SaveDeviceAccess(string mac, bool enabled)
    {
        _trafficEngine.SetDeviceInternetEnabled(mac, enabled);
        _previouslyAllowed.Remove(mac);
        if (!_databaseReady) return;
        try
        {
            _database.RecordEvent(mac, enabled ? "INTERNET_ALLOWED" : "INTERNET_BLOCKED",
                enabled ? "Internet access enabled by user." : "Internet access blocked by user.");
        }
        catch (Exception ex) { Trace.TraceError(ex.Message); }
    }

    private void ToggleDeviceInternet_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle || toggle.DataContext is not DeviceRow device) return;
        var snapshot = _trafficEngine.GetDevice(device.MacAddress);
        if (toggle.IsChecked == true && snapshot?.QuotaExceeded == true)
        {
            device.InternetEnabled = false;
            toggle.GetBindingExpression(ToggleButton.IsCheckedProperty)?.UpdateTarget();
            UpdateDeviceRowsFromEngine();
            var quotaMessage = $"{device.MacAddress} has reached its quota. Increase the quota before enabling its internet.";
            QuotaStatusText.Message = quotaMessage;
            ManagementStatusText.Message = quotaMessage;
            return;
        }
        var enabled = toggle.IsChecked == true;
        try { SaveDeviceAccess(device.MacAddress, enabled); }
        catch (Exception ex)
        {
            UpdateDeviceRowsFromEngine();
            toggle.GetBindingExpression(ToggleButton.IsCheckedProperty)?.UpdateTarget();
            ThemedMessageDialog.Show(T("Access was not changed. ", "لم تتغير الصلاحية. ") + ex.Message,
                "RoutePilot", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        SyncMonitorClientsAndPolicies();
        device.InternetEnabled = enabled;
        var toggleStatus = _trafficMonitor?.EnforcementError is string failure
            ? $"Saved approval for {device.MacAddress}, but WFP reported: {failure}"
            : enabled
                ? $"MAC access allowed for {device.DeviceType} ({device.MacAddress})."
                : $"WFP accepted the block request for {device.MacAddress}; verify Internet access is actually stopped. Wi-Fi association should remain unchanged.";
        QuotaStatusText.Message = toggleStatus;
        ManagementStatusText.Message = toggleStatus;
        UpdateDeviceRowsFromEngine();
    }

    private void LoadQuotaState()
    {
        _quotaState = _quotaFile.Read<QuotaState>(_quotaStatePath, loaded =>
        {
            loaded.Policies ??= new();
            loaded.Calendar ??= new();
            loaded.ManualResetMonths ??= new();
            var calendar = loaded.Calendar;
            calendar.Daily ??= new();
            calendar.Weekly ??= new();
            calendar.Monthly ??= new();
            calendar.History ??= new();
            calendar.MonthTotals ??= new();
            if (calendar.History.Values.Any(value => value == null) ||
                loaded.TotalQuotaGb is < 0 or > 100000000 ||
                loaded.DeviceQuotas?.Any(pair => pair.Value < 0 || pair.Value > long.MaxValue /
                    QuotaToBytes(1, loaded.DeviceQuotaUnits?.GetValueOrDefault(pair.Key) ?? "GB")) == true ||
                loaded.Policies.Groups == null || loaded.Policies.Profiles == null || loaded.Policies.History == null ||
                loaded.Policies.History.Values.Any(value => value == null) ||
                loaded.Policies.Groups.Any(group => group == null || group.Members == null ||
                    group.Members.Any(string.IsNullOrWhiteSpace) || group.RenewalDay is < 1 or > 31) ||
                loaded.Policies.Profiles.Any(profile => profile == null))
                throw new InvalidDataException("Invalid saved quota data.");
        });
        _quotaState.DeviceQuotas ??= new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        _quotaState.DeviceQuotaUnits ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _quotaState.DeviceQuotaPeriods ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _quotaState.DeviceQuotaPeriodUsedBytes ??= new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        _quotaState.DeviceQuotaPeriodKeys ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _quotaState.DeviceQuotaWarningsShown ??= new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(_quotaState.HotspotSessionKey))
            _quotaState.HotspotSessionKey = Guid.NewGuid().ToString("N");
    }

    private void EnsureCurrentMonthUsage(bool saveWhenChanged = false, DateTime? localTime = null)
    {
        var currentMonth = (localTime ?? DateTime.Now).ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        var changed = false;
        if (string.IsNullOrWhiteSpace(_quotaState.UsageMonthKey))
        {
            // Migration: carry the previous saved aggregate total into the current month once,
            // so updating the app does not unexpectedly erase the user's existing number.
            if (_quotaState.MonthlyUsedBytes <= 0)
                _quotaState.MonthlyUsedBytes = Math.Max(0, _quotaState.LifetimeUsedBytes);
            _quotaState.LifetimeUsedBytes = 0;
            _quotaState.UsageMonthKey = currentMonth;
            changed = true;
        }
        else if (!string.Equals(_quotaState.UsageMonthKey, currentMonth, StringComparison.Ordinal))
        {
            var previousMonth = _quotaState.UsageMonthKey;
            _quotaState.MonthlyUsedBytes=_quotaState.Calendar.SwitchTotal(previousMonth,currentMonth,_quotaState.MonthlyUsedBytes);
            _quotaState.UsageMonthKey = currentMonth;
            changed = true;
            if (_databaseReady) _database.RecordEvent(null, "MONTHLY_USAGE_SWITCH", $"Monthly usage summary automatically rolled from {previousMonth} to {currentMonth}.");
        }
        if (changed && saveWhenChanged) SaveQuotaState();
    }

    private void RecoverMonth_Click(object sender,RoutedEventArgs e)
    {
        if(!_databaseReady) return;
        if(ThemedMessageDialog.Show(T("Restore this month from retained reports? This can undo a manual reset and reapply individual limits. Higher current counters are kept.",
            "استعادة الشهر الحالي من التقارير المتاحة؟ قد يُلغى التصفير اليدوي وتُطبق حدود الأجهزة مجددًا. لن تنخفض العدادات الحالية."),
            T("Recover month","استعادة الشهر"),MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        try
        {
            EnsureCurrentMonthUsage();
            EnsureDeviceQuotaPeriods();
            CollectTrafficSamples();
            FlushReportUsageBuffer();
            var start=DeviceCalendarUsage.MonthStart(DateTime.Today);
            ReconcileMonthlyUsage(explicitRecovery: true);
            OfferMissingLimits();
            if (AllDevicesGrid.SelectedItem is DeviceRow selected && !HasDesktopDraft(selected.MacAddress, "quota"))
                LoadQuotaEditor(selected);
            var groups=_quotaState.Policies.Groups;
            for(int i=0;i<groups.Count;i++)
                if(groups[i].Cycle==start) groups[i]=groups[i] with { Contributions=null };
            ReconcileGroups(_quotaState.Policies);
            SaveQuotaState(true);
            SyncMonitorClientsAndPolicies();
            UpdateMonthlyUsageFooter();
            UpdateDeviceRowsFromEngine();
            ManagementStatusText.Message=T("Recovered available monthly usage. ","تم استرجاع المتاح من استهلاك الشهر. ")+FormatUsage(_quotaState.MonthlyUsedBytes);
        }
        catch(Exception error) { ManagementStatusText.Message=error.Message; }
    }

    private void ResetMonthlyUsage_Click(object sender, RoutedEventArgs e)
    {
        EnsureCurrentMonthUsage(saveWhenChanged: true);
        var answer = ThemedMessageDialog.Show(
            "Reset monthly usage for all devices, including offline devices?\n\n" +
            "The monthly summary and Monthly column will start at zero. Approved devices blocked by a monthly quota can regain access. " +
            "Session, daily, weekly and Total counters and report history are preserved.",
            "Reset monthly usage", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
        {
            try { ResetMonthlyUsage(); }
            catch (Exception ex) { QuotaStatusText.Message = ex.Message; }
        }
    }

    private void ResetMonthlyUsage()
    {
        // Account for pending traffic in the other cycles before renewing the month.
        CollectTrafficSamples();
        ResetMonthAt(DateTime.Now);
    }

    internal void ResetMonthAt(DateTime now)
    {
        EnsureCurrentMonthUsage(localTime: now);
        EnsureDeviceQuotaPeriods(localTime: now);
        var month = GetQuotaPeriodKey("Monthly", now);
        MeterCheckpoint.Recover(MeterFolder);
        var prior = JsonSerializer.Deserialize<QuotaState>(JsonSerializer.Serialize(_quotaState))!;
        var pending = _meterSavePending;
        _quotaState.ManualResetMonths.Add(month);
        _quotaState.MonthlyUsedBytes = 0;
        _quotaState.UsageMonthKey = month;
        _quotaState.Calendar.Monthly.Clear();
        var groups=_quotaState.Policies.Groups;
        for(int i=0;i<groups.Count;i++)
            if(groups[i].RenewalDay==1) groups[i]=groups[i] with { Used=0, Contributions=new() };
        _quotaState.CalendarMigrated = true; // Never import pre-reset report history again.
        var monthlyDevices = _quotaState.DeviceQuotaPeriods.Keys
            .Where(mac => GetDeviceQuotaPeriod(mac) == "Monthly").ToArray();
        foreach (var mac in monthlyDevices)
        {
            _quotaState.DeviceQuotaPeriodUsedBytes[mac] = 0;
            _quotaState.DeviceQuotaPeriodKeys[mac] = month;
            _quotaState.DeviceQuotaWarningsShown.Remove(mac);
        }
        var previousUsage = monthlyDevices.ToDictionary(mac=>mac,mac=>_trafficEngine.GetDevice(mac)?.QuotaUsedBytes);
        _trafficEngine.ResetQuotaUsage(monthlyDevices, persist: false);
        _meterSavePending = true;
        try { SaveQuotaState(strict:true); }
        catch
        {
            // The rename publishes both snapshots. A published pair must complete on recovery.
            if (!Directory.Exists(IOPath.Combine(MeterFolder,"meter.pending")))
            {
                _quotaState=prior;
                _meterSavePending=pending;
                foreach (var (mac,used) in previousUsage)
                    if (used.HasValue) _trafficEngine.SetDeviceQuotaUsedBytes(mac,used.Value,persist:false);
            }
            throw;
        }
        SyncMonitorClientsAndPolicies();
        UpdateMonthlyUsageFooter();
        UpdateDeviceRowsFromEngine();
        UpdateHomeDashboard();
        ManagementStatusText.Message = QuotaStatusText.Message = _trafficMonitor?.EnforcementError is string error
            ? $"Monthly usage reset. Filter error: {error}"
            : "Monthly usage reset for all devices. Monthly allowances renewed.";
        if (_databaseReady) _database.RecordEvent(null, "MONTHLY_USAGE_RESET", "Monthly summary, device usage and monthly allowances reset.");
    }

    private void ResetDeviceTotals_Click(object sender, RoutedEventArgs e)
    {
        var answer = ThemedMessageDialog.Show(
            "Reset the Total column and cumulative download and upload counters for all devices, including offline devices?\n\n" +
            "This cannot be undone. Monthly usage, sessions, quotas, approvals and report history are preserved.",
            "Reset device totals", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;
        try { ResetDeviceTotals(); }
        catch (Exception ex) { QuotaStatusText.Message = ex.Message; }
    }

    private void ResetDeviceTotals()
    {
        CollectTrafficSamples();
        _trafficEngine.ResetLifetimeTotals();
        UpdateDeviceRowsFromEngine();
        ManagementStatusText.Message = QuotaStatusText.Message = "Device totals reset. Usage toward quotas is unchanged.";
        if (_databaseReady) _database.RecordEvent(null, "DEVICE_TOTALS_RESET", "Cumulative download and upload counters reset for all devices.");
    }

    private void UpdateMonthlyUsageFooter()
    {
        LifetimeUsageFooter.Message = $"Monthly usage · {FormatUsage(_quotaState.MonthlyUsedBytes)}";
    }

    private string MeterFolder => IOPath.GetDirectoryName(_quotaStatePath)!;

    private void WriteQuotaSnapshot(string path)
    {
        _quotaFile.RequireWritable();
        // Startup migration can save before SQLite is open. Preserve any receipt until replay.
        if (_databaseReady)
            _quotaState.PendingReports = _reportUsageBuffer.Count == 0 ? null :
                new PendingReports(_quotaState.PendingReports?.Id ?? Guid.NewGuid(), DateTime.UtcNow,
                    _reportUsageBuffer.Select(pair => new UsageDelta(pair.Key.Mac, pair.Key.Hour,
                        pair.Value.Download, pair.Value.Upload, pair.Value.SampleUtc)).ToArray(), _sessionBuffer.Values.ToArray());
        MeterCheckpoint.Write(path, JsonSerializer.Serialize(_quotaState, new JsonSerializerOptions { WriteIndented = true }));
    }

    private void SaveQuotaState(bool strict = false)
    {
        try
        {
            if (_meterSavePending)
            {
                MeterCheckpoint.Save(MeterFolder, _trafficEngine.WriteMeterSnapshot, WriteQuotaSnapshot);
                _meterSavePending = false;
                return;
            }
            MeterCheckpoint.Recover(MeterFolder);
            Directory.CreateDirectory(MeterFolder);
            var temp = _quotaStatePath + ".tmp";
            WriteQuotaSnapshot(temp);
            File.Move(temp, _quotaStatePath, overwrite: true);
        }
        catch (Exception ex) { if (strict) throw; QuotaStatusText.Message = $"Could not save quota settings: {ex.Message}"; }
    }

    private void CheckDeviceQuotaWarnings()
    {
        foreach (var pair in _quotaState.DeviceQuotas.ToArray())
        {
            var mac = pair.Key;
            var quotaValue = pair.Value;
            var unit = _quotaState.UnitFor(mac);
            var limitBytes = (long)QuotaToBytes(quotaValue, unit);
            if (limitBytes <= 0) continue;

            EnsureDeviceQuotaPeriodForMac(mac, DateTime.Now);
            var usedBytes = Math.Max(0, _quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(mac));
            if (usedBytes >= limitBytes || usedBytes * 100m < limitBytes * 80m) continue;
            if (!_quotaState.DeviceQuotaWarningsShown.TryGetValue(mac, out var shown) || shown == null)
            {
                shown = new List<int>();
                _quotaState.DeviceQuotaWarningsShown[mac] = shown;
            }

            var level = QuotaWarnings.Take(usedBytes, limitBytes, shown);
            if (level == 0) continue;
            var deviceName = _allDevices.FirstOrDefault(d => d.MacAddress.Equals(mac, StringComparison.OrdinalIgnoreCase))?.DeviceType
                ?? _devices.FirstOrDefault(d => d.MacAddress.Equals(mac, StringComparison.OrdinalIgnoreCase))?.DeviceType
                ?? mac;
            var period = GetDeviceQuotaPeriod(mac);

            var percent = (int)(100m * usedBytes / limitBytes);
            var alertMessage = T(
                $"{deviceName} has used {FormatUsage(usedBytes)} of {FormatUsage(limitBytes)} ({period}, {percent}%).",
                $"استهلك {deviceName} ‏{FormatUsage(usedBytes)} من {FormatUsage(limitBytes)} ({percent}%).");
            ShowNotification(NotificationKind.Quota, level == 90 ? "Quota almost used" : "Quota warning", alertMessage);
            if (_databaseReady)
            {
                _database.RecordQuotaAlert(mac, period, level, usedBytes, limitBytes, alertMessage);
                _database.RecordEvent(mac, $"QUOTA_WARNING_{level}", alertMessage);
            }
            SaveQuotaState();
        }
    }

    private void ShowNotification(NotificationKind kind, string title, string message)
    {
        if (_exitCleanupCompleted || !_engineSettings.AllowsNotification(kind)) return;
        try
        {
            title = UiLanguage.Display(title);
            message = UiLanguage.Display(message);
            var toast = new Window
            {
                FlowDirection = UiLanguage.Current.Direction,
                Title = title,
                Width = 370,
                Height = 126,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Background = System.Windows.Media.Brushes.Transparent,
                ShowInTaskbar = false,
                Topmost = true,
                ShowActivated = false,
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.Manual
            };

            var border = new Border
            {
                Background = ThemeService.Brush("PanelBrush"),
                BorderBrush = ThemeService.Brush("WarningBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14)
            };
            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var header = new TextBlock
            {
                Text = title,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = ThemeService.Brush("WarningBrush"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(header, 0);
            Grid.SetColumn(header, 0);
            layout.Children.Add(header);
            var close = new Button
            {
                Content = "×", Width = 24, Height = 24, Padding = new Thickness(0),
                Background = System.Windows.Media.Brushes.Transparent, Foreground = ThemeService.Brush("TextBrush"),
                BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand
            };
            Grid.SetRow(close, 0); Grid.SetColumn(close, 1);
            layout.Children.Add(close);
            var body = new TextBlock
            {
                Text = message,
                Foreground = ThemeService.Brush("BodyBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            Grid.SetRow(body, 1); Grid.SetColumnSpan(body, 2);
            layout.Children.Add(body);
            border.Child = layout;
            toast.Content = border;
            close.Click += (_, _) => toast.Close();

            var entry = (toast, kind);
            _activeNotifications.Add(entry);
            PositionNotifications();
            toast.Closed += (_, _) =>
            {
                _activeNotifications.Remove(entry);
                PositionNotifications();
            };
            toast.Show();

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
            timer.Tick += (_, _) => { timer.Stop(); if (toast.IsVisible) toast.Close(); };
            toast.Closed += (_, _) => timer.Stop();
            timer.Start();
        }
        catch
        {
            // Notifications must not interfere with packet metering or quota enforcement.
            ManagementStatusText.Message = title + ": " + message;
            ManagementStatusText.Foreground = ThemeService.Brush("WarningBrush");
        }
    }

    private void PositionNotifications()
    {
        var workArea = SystemParameters.WorkArea;
        for (var i = 0; i < _activeNotifications.Count; i++)
        {
            var toast = _activeNotifications[i].Toast;
            toast.Left = workArea.Right - toast.Width - 16;
            toast.Top = workArea.Bottom - toast.Height - 16 - (i * (toast.Height + 8));
        }
    }

    private readonly ClockChangeDetector _clockChanges=new(DateTime.UtcNow,Environment.TickCount64);
    private bool _clockRefreshPending;

    private void QuotaTimer_Tick(object? sender, EventArgs e)
    {
        try { RefreshMeter(); }
        catch (Exception ex)
        {
            Trace.TraceError(ex.ToString());
            TrafficEngineStatusText.Message = T("Monitoring error: ", "خطأ في المراقبة: ") + ex.Message;
            TrafficEngineStatusText.Foreground = ThemeService.Brush("DangerBrush");
        }
    }

    private long _nextMeterStop;
    private void RefreshMeter()
    {
        if(_exiting) return;
        // A silent capture loss would leave the route open with frozen quotas.
        // Only stop a session owned by this window, never an external hotspot.
        if (_trafficMonitor is { IsRunning: false, FailureMessage: { } error } &&
            (_ethernetSharingActive || _managedHotspot != null) && _routeGate.CurrentCount > 0 &&
            Environment.TickCount64 >= _nextMeterStop)
        {
            _nextMeterStop = Environment.TickCount64 + 30000;
            _ = RunRouteChangeAsync(async () =>
            {
                var reason = T("Traffic monitoring stopped. ", "توقفت مراقبة الاستهلاك. ") + error;
                if (_ethernetSharingActive) await StopEthernetSharingInternalAsync(reason, preserveRoute: true);
                else if (_managedHotspot != null) await StopHotspotInternalAsync(reason, preserveRoute: true);
                if (!_ethernetSharingActive && _managedHotspot == null)
                    RoutingStatusText.Message = reason + T(" Restart sharing.", " أعد تشغيل المشاركة.");
            });
            return;
        }
        _clockRefreshPending |= _clockChanges.Observe(DateTime.UtcNow,Environment.TickCount64);
        var reconcileClock=_clockRefreshPending && !_startingRoute && _routeGate.CurrentCount>0;
        if(reconcileClock)
        {
            _clockRefreshPending=false;
            _lastReportsRefreshUtc=_lastHomeChartsRefreshUtc=_lastReportUsageFlushUtc=_lastWebsiteBlockRefreshUtc=DateTime.MinValue;
            _nameCache.Clear();
            StopWebsiteObservers();
            _websiteRefresh?.Cancel();
            _websiteCaches.Clear();
            _policyMinute=-1;
        }
        else TickPolicies();
        RetryWeb();
        RefreshRouteState(reconcileClock);
        if (_ethernetSharingActive && _fixedIcsPlan is { } plan && !_exiting && _routeGate.CurrentCount > 0)
        {
            try
            {
                var source = FindAdapterById(_icsSourceAdapterId);
                var target = FindAdapterById(_icsTargetAdapterId);
                if (source == null || target == null) throw new InvalidOperationException("Reconnect both Ethernet sharing adapters.");
                var current = EthernetAddressService.Plan(source, target, plan.Address.ToString());
                if (Environment.TickCount64 >= _nextGatewayRecovery &&
                    EthernetAddressService.CanRecover(_engineSettings.RecoverIcsGateway, plan, current))
                {
                    _nextGatewayRecovery = Environment.TickCount64 + 60000;
                    _ = RunRouteChangeAsync(() => RecoverGatewayAsync(source, target, plan));
                }
                else EthernetAddressService.CheckFixedAddress(plan, current);
            }
            catch (Exception ex)
            {
                _ = RunRouteChangeAsync(async () =>
                {
                    await StopEthernetSharingInternalAsync(ex.Message,preserveRoute:true);
                    if (!_ethernetSharingActive) RoutingStatusText.Message = "ICS stopped. " + ex.Message;
                });
                return;
            }
        }
        // Settle the outgoing day before computing the next group's carry.
        var collected = _trafficMonitor?.IsRunning == true && _quotaState.Calendar.Day != DateTime.Today;
        if (collected) CollectTrafficSamples();
        EnsureCurrentMonthUsage(saveWhenChanged: true);
        var periodChanged=EnsureDeviceQuotaPeriods(saveWhenChanged: true) || collected;
        if(reconcileClock)
        {
            // Reuse the existing capture and WFP session. Never restart ICS or
            // remove manual access controls because the wall clock moved.
            if(_trafficMonitor?.IsRunning==true) RefreshDevices_Click(this,new RoutedEventArgs());
            var local=DateTime.Now;
            _policyMinute=local.Hour*60+local.Minute+1440*(int)local.DayOfWeek;
            _=RefreshWebsiteBlockRulesAsync();
            RecordHealth("CLOCK_CHANGED",T("System clock changed. Rechecked sharing, device quotas and website rules.",
                "تغيّر توقيت النظام. تمت مراجعة المشاركة وحصص الأجهزة وقواعد المواقع."));
        }
        if (periodChanged || reconcileClock)
        {
            SyncMonitorClientsAndPolicies();
            UpdateDeviceRowsFromEngine();
        }
        UpdateMonthlyUsageFooter();
        CheckDeviceQuotaWarnings();
        if (_trayIcon != null)
        {
            var label = $"RoutePilot · {RoutingIndicatorText.Text} · {FormatUsage(_quotaState.MonthlyUsedBytes)}";
            if (_trayIcon.Text != label && label.Length < 64) _trayIcon.Text = label;
        }
        if (MainTabControl.SelectedIndex == 4 && IsVisible) UpdateAppStatus();
        if (IsVisible && MainTabControl.SelectedIndex == 3 && DateTime.UtcNow - _lastReportsRefreshUtc >= TimeSpan.FromSeconds(10))
            RefreshReportsData();
        if (_databaseReady && _engineSettings.WebsiteFiltersEnabled && _websiteRefresh == null && DateTime.UtcNow - _lastWebsiteBlockRefreshUtc >= TimeSpan.FromMinutes(1))
            _ = RefreshWebsiteBlockRulesAsync();
        try
        {
            if (_trafficMonitor?.IsRunning != true)
            {
                var stoppedStatus = _trafficMonitor?.Status ?? "Packet meter: OFF";
                TrafficEngineStatusText.Message = stoppedStatus;
                TrafficEngineStatusText.Foreground = _trafficMonitor?.FailureMessage is null
                    ? ThemeService.Brush("MutedBrush")
                    : ThemeService.Brush("DangerBrush");
                foreach (var row in _devices)
                {
                    row.CanControlInternet = false;
                    row.SpeedText = "—";
                }
                UpdateDeviceRowsFromEngine();
                return;
            }
            if (!collected) CollectTrafficSamples();
            CheckDeviceQuotaWarnings();
            UpdateDeviceRowsFromEngine();
            SyncMonitorClientsAndPolicies();
            if (_trafficMonitor != null)
            {
                TrafficEngineStatusText.Message = _trafficMonitor.Status;
                TrafficEngineStatusText.Foreground = _trafficMonitor.EnforcementError is null
                    ? ThemeService.Brush("SuccessBrush")
                    : ThemeService.Brush("DangerBrush");
                if (_managedHotspot != null && !_ethernetSharingActive)
                    WifiDhcpStatus.Text = T("Last DHCP message on Wi-Fi: ", "آخر رسالة DHCP على الواي فاي: ") +
                        (_trafficMonitor.LastDhcp ?? T("none observed", "لم تُرصد رسائل"));
                TrafficEngineStatusText.ToolTip = $"Skipped under load: {_visits.Skipped} visit records, {_answers.Skipped} DNS updates. Frames observed on hotspot adapter: {_trafficMonitor.PacketsSeen:N0}; frames matched to clients: {_trafficMonitor.ClientPacketsSeen:N0}; download: {FormatUsage(_trafficMonitor.DownloadBytes)}; upload: {FormatUsage(_trafficMonitor.UploadBytes)}; clients currently blocked by WFP: {_trafficMonitor.BlockedClientCount}.";
            }
            UpdateQuotaStatus(_quotaStopRequested
                ? (_trafficMonitor?.EnforcementError is null ? "Total quota reached; WFP block requests applied. Verify clients have lost Internet access." : "Total quota reached; WFP filter error requires attention.")
                : null);
        }
        catch (Exception ex)
        {
            TrafficEngineStatusText.Message = $"Packet meter error: {ex.Message}";
            TrafficEngineStatusText.Foreground = ThemeService.Brush("DangerBrush");
        }
        finally
        {
            // Keep the Home cards and charts fresh without querying chart data on every tick.
            UpdateHomeDashboard();
        }
    }

    private void CollectTrafficSamples()
    {
        var monitor = _trafficMonitor;
        if (monitor == null) return;
        var tick = Stopwatch.GetTimestamp();
        var elapsed = Math.Max(0.1, Stopwatch.GetElapsedTime(_lastMeterTick, tick).TotalSeconds);
        _lastMeterTick = tick;
        ApplyTrafficBatch(monitor.DrainSamples(elapsed), DateTime.Now);
        if (DateTime.UtcNow - _lastReportUsageFlushUtc >= TimeSpan.FromSeconds(10)) FlushReportUsageBuffer();
    }

    internal void ApplyTrafficBatch(IReadOnlyList<TrafficSample> samples, DateTime localNow)
    {
        // Normally one day. Preserve each side of a boundary even when the UI
        // thread was busy and the capture was drained after midnight.
        bool changed = false;
        if (samples.All(s => s.Timestamp.LocalDateTime.Date == localNow.Date))
            changed = ApplyTrafficDay(samples, localNow);
        else
            foreach (var day in samples.GroupBy(s => s.Timestamp.LocalDateTime.Date).OrderBy(g => g.Key))
                changed |= ApplyTrafficDay(day.ToArray(), day.Max(s => s.Timestamp.LocalDateTime));

        if (_quotaState.Calendar.Day != localNow.Date)
        {
            EnsureCurrentMonthUsage(localTime: localNow);
            changed |= EnsureDeviceQuotaPeriods(localTime: localNow);
        }
        if (_meterSavePending || changed) SaveQuotaState();
        UpdateMonthlyUsageFooter();
    }

    private bool ApplyTrafficDay(IReadOnlyList<TrafficSample> samples, DateTime sampleNow)
    {
        long receivedAndSent = 0;
        EnsureCurrentMonthUsage(localTime: sampleNow);
        var switched = _quotaState.Calendar.Day != sampleNow.Date && EnsureDeviceQuotaPeriods(localTime: sampleNow);
        foreach (var sample in samples)
            EnsureDeviceQuotaPeriodForMac(sample.DeviceKey, sampleNow);
        var groupChanged = _quotaState.Policies.Accrue(sampleNow,samples);
        Dictionary<string, long>? sessions = null;
        if (_databaseReady && samples.Any(s => s.BytesReceived > 0 || s.BytesSent > 0))
        {
            try { sessions = _database.ActiveSessionIds(); }
            catch (Microsoft.Data.Sqlite.SqliteException ex) { ManagementStatusText.Message = $"Session lookup failed: {ex.Message}"; }
        }
        _trafficEngine.ProcessBatch(samples, _quotaState.DeviceQuotaPeriodUsedBytes, persist: false);
        foreach (var sample in samples)
        {
            var downDelta = Math.Max(0, sample.BytesReceived);
            var upDelta = Math.Max(0, sample.BytesSent);
            if (_databaseReady && (downDelta > 0 || upDelta > 0))
            {
                if (sessions != null && sessions.TryGetValue(sample.DeviceKey, out var id))
                {
                    var priorSession = _sessionBuffer.GetValueOrDefault(id);
                    _sessionBuffer[id] = new SessionDelta(id, sample.DeviceKey,
                        SaturatingAdd(priorSession?.Download ?? 0, downDelta),
                        SaturatingAdd(priorSession?.Upload ?? 0, upDelta));
                }
                var now = sample.Timestamp.UtcDateTime;
                var key = (sample.DeviceKey, now.AddTicks(-(now.Ticks % TimeSpan.TicksPerHour)), sampleNow.Date);
                var prior = _reportUsageBuffer.GetValueOrDefault(key);
                _reportUsageBuffer[key] = (SaturatingAdd(prior.Download, downDelta), SaturatingAdd(prior.Upload, upDelta), now);
            }
            var deviceDelta = SaturatingAdd(downDelta, upDelta);
            _quotaState.Calendar.Add(sample.DeviceKey, deviceDelta);
            var newCycleUsed = SaturatingAdd(_quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(sample.DeviceKey), deviceDelta);
            _quotaState.DeviceQuotaPeriodUsedBytes[sample.DeviceKey] = newCycleUsed;

            receivedAndSent = SaturatingAdd(receivedAndSent, deviceDelta);
        }
        _quotaState.TotalUsedBytes = _trafficEngine.SessionTotalBytes;
        _quotaState.MonthlyUsedBytes = SaturatingAdd(_quotaState.MonthlyUsedBytes, receivedAndSent);
        _meterSavePending |= receivedAndSent > 0;
        return switched || groupChanged;
    }

    private void UpdateDeviceRowsFromEngine()
    {
        var meterOn = _trafficMonitor?.IsRunning == true;
        foreach (var row in _devices.Concat(_allDevices))
        {
            var snapshot = _trafficEngine.GetDevice(row.MacAddress);
            if (snapshot == null) continue;
            UpdateMonthlyRow(row);
            row.UsageText = meterOn && row.IsOnline ? FormatUsage(snapshot.SessionTotalBytes) : (row.IsOnline ? row.UsageText : "—");
            row.TotalUsageText = FormatUsage(snapshot.LifetimeTotalBytes);
            row.DownloadTotalText = FormatUsage(snapshot.LifetimeReceivedBytes);
            row.UploadTotalText = FormatUsage(snapshot.LifetimeSentBytes);
            row.SpeedText = meterOn && row.IsOnline ? FormatSpeed(snapshot.DownloadKbps, snapshot.UploadKbps) : "—";
            if (meterOn && row.IsOnline)
            {
                row.SpeedHistory.Add(snapshot.DownloadKbps + snapshot.UploadKbps);
                while (row.SpeedHistory.Count > 30) row.SpeedHistory.RemoveAt(0);
            }
            var overview = _devices.Contains(row);
            SetOverviewQuota(row, snapshot.QuotaPercent, _quotaState.Policies.For(row.MacAddress));
            row.QuotaText = overview ? FormatQuota(snapshot) : FormatQuotaForDevice(snapshot, row.MacAddress);
            row.DownloadLimitMbps = snapshot.DownloadLimitMbps;
            row.UploadLimitMbps = snapshot.UploadLimitMbps;
            row.QuotaExceeded = snapshot.QuotaExceeded;
            row.InternetEnabled = _quotaState.Policies.Resolve(snapshot).Allowed;
            row.CanControlInternet = meterOn;
        }
        UpdateSelectedDetails();
        UpdateManagementSummary();
    }

    private readonly DispatcherBuffer<(object? Sender, SiteVisitDetectedEventArgs Visit)> _visits;

    private void TrafficMonitor_SiteVisitDetected(object? sender, SiteVisitDetectedEventArgs e) =>
        _visits.Post((sender, e));

    private void SaveVisits(List<(object? Sender, SiteVisitDetectedEventArgs Visit)> batch)
    {
        if (!_databaseReady) return;
        if (!_exitCleanupCompleted && _engineSettings.WebsiteFiltersEnabled)
        {
            foreach (var (sender, visit) in batch)
            {
                if (!ReferenceEquals(sender, _trafficMonitor) ||
                    !(visit.Method == "DNS" || visit.Method.StartsWith("DNS · ", StringComparison.Ordinal))) continue;
                try { _observeWebsiteHost?.Invoke(visit.Domain); }
                catch (Exception ex) { WebsiteBlockStatusText.Message = ex.Message; }
            }
        }
        _database.RecordSiteVisits(batch.Select(item => item.Visit));
    }

    private void FlushReportUsageBuffer()
    {
        if (!_databaseReady || _reportUsageBuffer.Count == 0) { _lastReportUsageFlushUtc = DateTime.UtcNow; return; }
        var now = DateTime.UtcNow;
        if (_meterSavePending) SaveQuotaState(strict: true);
        _database.CommitReports(_quotaState.PendingReports ?? throw new InvalidOperationException("Missing usage checkpoint."));
        _quotaState.PendingReports = null;
        _reportUsageBuffer.Clear();
        _sessionBuffer.Clear();
        _lastReportUsageFlushUtc = now;
    }

    private void TrafficMonitor_DeviceQuotaReached(object? sender, DeviceQuotaExceededEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!ReferenceEquals(sender, _trafficMonitor)) return;
            CollectTrafficSamples();
            if (_trafficEngine.GetDevice(e.MacAddress)?.QuotaExceeded != true) return;
            UpdateDeviceRowsFromEngine();
            QuotaStatusText.Message = _trafficMonitor?.EnforcementError is null
                ? $"Device quota reached: {e.MacAddress}. WFP accepted a block request; verify Internet access is stopped."
                : $"Device quota reached: {e.MacAddress}, but the block filter failed: {_trafficMonitor.EnforcementError}";
            if (_databaseReady)
            {
                var used = _quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(e.MacAddress);
                var limit = _quotaState.DeviceQuotas.TryGetValue(e.MacAddress, out var q) ? (long)QuotaToBytes(q, _quotaState.UnitFor(e.MacAddress)) : 0;
                var period = GetDeviceQuotaPeriod(e.MacAddress);
                _database.RecordQuotaAlert(e.MacAddress, period, 100, used, limit, QuotaStatusText.Message);
                _database.RecordEvent(e.MacAddress, "QUOTA_EXCEEDED", QuotaStatusText.Message);
            }
        }));
    }

    private void TrafficMonitor_TotalQuotaReached(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_exiting || _quotaStopRequested || sender is not L2HotspotTrafficMonitor { IsWifi:true } || !ReferenceEquals(sender, _trafficMonitor)) return;
            if (!SessionStillExceeded()) return;
            _quotaStopRequested = true;
            if (_databaseReady)
            {
                var limit = (long)QuotaToBytes(_quotaState.TotalQuotaGb, "GB");
                var used = _trafficMonitor?.SessionTotalBytes ?? _trafficEngine.SessionTotalBytes;
                var message = $"Global output quota reached at {FormatUsage(used)} of {FormatUsage(limit)}. The active sharing route will be stopped.";
                _database.RecordQuotaAlert(null, "Global", 100, used, limit, message);
                _database.RecordEvent(null, "GLOBAL_QUOTA_EXCEEDED", message);
            }
            // Only a Wi-Fi session limit can stop sharing.
            _ = StopAtQuotaAsync(sender);
        }));
    }

    private bool SessionStillExceeded() => !_ethernetSharingActive && _trafficMonitor is { IsWifi:true } meter &&
        L2HotspotTrafficMonitor.SessionExceeded(true,true,(long)QuotaToBytes(_quotaState.TotalQuotaGb,"GB"),meter.SessionTotalBytes);

    private async Task StopAtQuotaAsync(object? monitor)
    {
        await _routeGate.WaitAsync();
        try
        {
            if (_exiting || !ReferenceEquals(monitor, _trafficMonitor)) return;
            if (_quotaStopRequested && SessionStillExceeded())
                await StopHotspotInternalAsync("Total hotspot quota reached — hotspot stopped automatically.");
        }
        finally { _routeGate.Release(); _routeRevision++; RefreshRouteState(true); }
    }

    private void UpdateQuotaStatus(string? prefix = null)
    {
        var usedBytes = _trafficEngine.SessionTotalBytes;
        var limitBytes = (long)QuotaToBytes(_quotaState.TotalQuotaGb, "GB");
        var text = _ethernetSharingActive ? $"Ethernet · WAN {FormatUsage(usedBytes)}" :
            limitBytes == 0 ? T($"Wi-Fi · {FormatUsage(usedBytes)} · Unlimited",$"واي فاي · {FormatUsage(usedBytes)} · بلا حد") :
            $"{FormatUsage(usedBytes)} / {FormatUsage(limitBytes)} used this hotspot session";
        if (!string.IsNullOrWhiteSpace(prefix)) text = prefix + "  •  " + text;
        QuotaStatusText.Message = text;
        UpdateMonthlyUsageFooter();
    }

    private static string FormatQuota(DeviceTrafficSnapshot snapshot) =>
        !snapshot.QuotaEnabled || snapshot.QuotaBytes <= 0 ? "Not set" : FormatUsage(snapshot.QuotaBytes);

    private string FormatQuotaForDevice(DeviceTrafficSnapshot snapshot, string mac) =>
        !snapshot.QuotaEnabled || snapshot.QuotaBytes <= 0
            ? "Not set"
            : $"{FormatUsage(snapshot.QuotaBytes)} / {GetDeviceQuotaPeriod(mac)}";

    internal static string FormatUsage(long bytes)
    {
        if (bytes < 0) bytes = 0;
        var mb = bytes / (1024m * 1024m);
        return mb >= 1024m ? $"{mb / 1024m:0.##} GB" : $"{mb:0.##} MB";
    }

    private static string FormatSpeed(double downloadKbps, double uploadKbps) =>
        $"↓ {FormatRate(downloadKbps)} ↑ {FormatRate(uploadKbps)}";

    private static string FormatRate(double kbps) => kbps >= 1000
        ? $"{kbps / 1000:0.##} Mbps"
        : $"{Math.Max(0, kbps):0.#} kbps";

    private static long SaturatingAdd(long a, long b) => a > long.MaxValue - b ? long.MaxValue : a + b;

    protected override void OnClosed(EventArgs e)
    {
        CleanupForExit();
        try { CloseWebFirewall(); }
        catch (Exception ex) { Debug.WriteLine(ex); }
        if (!_reallyClosing) _ = CloseDashboardAsync();
        base.OnClosed(e);
    }
}
