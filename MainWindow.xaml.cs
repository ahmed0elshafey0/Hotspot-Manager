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
    private EngineSettings _engineSettings = new();
    private QuotaState _quotaState = new();
    private List<HotspotClientAddresses> _lastDiscoveredClients = new();
    private DateTime _lastMeterSampleUtc = DateTime.UtcNow;
    private bool _quotaStopRequested;
    private readonly List<Window> _activeQuotaToasts = new();
    private readonly Dictionary<string, (long Download, long Upload)> _reportUsageBuffer = new(StringComparer.OrdinalIgnoreCase);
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
    private IPAddress[] _resolvedBlockedWebsiteAddresses = Array.Empty<IPAddress>();
    private DateTime _lastWebsiteBlockRefreshUtc = DateTime.MinValue;
    private bool _websiteBlockRefreshInProgress;

    private sealed class WebsiteBlockRuleDisplayRow
    {
        public long Id { get; init; }
        public string Domain { get; init; } = string.Empty;
        public bool IsEnabled { get; init; }
        public string ResolvedAddresses { get; init; } = "—";
        public string Status { get; init; } = string.Empty;
        public string ToggleLabel => IsEnabled ? "Disable" : "Enable";
    }

    private sealed class EngineSettings
    {
        public string PrimaryDns { get; set; } = "1.1.1.1";
        public string SecondaryDns { get; set; } = "1.0.0.1";
    }

    private sealed class QuotaState
    {
        public decimal TotalQuotaGb { get; set; } = 20m;
        [System.Text.Json.Serialization.JsonIgnore]
        public long TotalUsedBytes { get; set; }
        // Legacy property is retained only to migrate older saved totals once.
        public long LifetimeUsedBytes { get; set; }
        public long MonthlyUsedBytes { get; set; }
        public string UsageMonthKey { get; set; } = "";
        public Dictionary<string, decimal> DeviceQuotas { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DeviceQuotaUnits { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DeviceQuotaPeriods { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, long> DeviceQuotaPeriodUsedBytes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> DeviceQuotaPeriodKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, List<int>> DeviceQuotaWarningsShown { get; set; } = new(StringComparer.OrdinalIgnoreCase);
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
        public Color Color { get; init; }
        public List<(DateTime Hour, long Bytes)> Points { get; init; } = new();
    }

    private readonly List<HomeDailyUsagePoint> _homeDailyUsagePoints = new();
    private readonly List<HomeDeviceTrafficSeries> _homeDeviceTrafficSeries = new();
    private DateTime _lastHomeChartsRefreshUtc = DateTime.MinValue;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private System.Drawing.Icon? _trayIconImage;
    private bool _reallyClosing;
    private bool _exitCleanupCompleted;

    public MainWindow()
    {
        InitializeComponent();
        InitializeTrayIcon();
        Closing += MainWindow_Closing;
        SourceInitialized += (_, _) => WindowTitleBarTheme.Apply(this);
        AdaptersGrid.ItemsSource = _adapters;
        AdapterSelector.ItemsSource = _adapters;
        TargetAdapterSelector.ItemsSource = _targetAdapters;
        DevicesGrid.ItemsSource = _devices;
        HomeConnectedDevicesGrid.ItemsSource = _devices;
        _allDevicesView = CollectionViewSource.GetDefaultView(_allDevices);
        _allDevicesView.Filter = FilterManagementDevice;
        AllDevicesGrid.ItemsSource = _allDevicesView;
        try { ReportsTabs.SelectedIndex = 0; } catch { }
        LoadQuotaState();
        EnsureCurrentMonthUsage(saveWhenChanged: true);
        EnsureDeviceQuotaPeriods(saveWhenChanged: true);
        try
        {
            _database.Initialize();
            _databaseReady = true;
            _database.RecoverOpenSessionsAtStartup();
            _database.RecordEvent(null, "APPLICATION_STARTED", "Hotspot Manager started.");
            // Preserve devices already known to the old traffic engine, even if they are offline now.
            foreach (var snapshot in _trafficEngine.Devices)
            {
                if (IsValidUnicastMac(snapshot.DeviceKey)) _database.EnsureHistoricalDevice(snapshot.DeviceKey);
            }
            LoadManagementDeviceRows(new List<DiscoveredClient>());
        }
        catch (Exception ex)
        {
            ManagementStatusText.Text = "Device history database unavailable: " + ex.Message;
            ManagementStatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
        }
        _quotaState.TotalUsedBytes = 0;
        SsidBox.Text = "XLR";
        PasswordBox.Password = "20012001";
        LoadEngineSettings();
        TotalQuotaBox.Text = (_quotaState.TotalQuotaGb * 1024m).ToString("0.##");
        TotalQuotaUnitCombo.SelectedIndex = 0;
        DeviceQuotaUnitCombo.SelectedIndex = 0;
        _trafficEngine.SetTotalQuota((long)QuotaToBytes(_quotaState.TotalQuotaGb, "GB"), true);
        _quotaTimer.Tick += QuotaTimer_Tick;
        _quotaTimer.Start();
        _deviceRefreshTimer.Tick += (_, _) => RefreshDevices_Click(this, new RoutedEventArgs());
        _deviceRefreshTimer.Start();
        RefreshAdapters();
        UpdateHomeDashboard();
        UpdateQuotaStatus("Start the hotspot to enable per-device live metering.");
        UpdateHomeDashboard();
        TrafficEngineStatusText.Text = "Packet meter: OFF";
        _ = RefreshWebsiteBlockRulesAsync();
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
        var openItem = new System.Windows.Forms.ToolStripMenuItem("Open Hotspot Manager");
        openItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ShowFromTray));
        var hideItem = new System.Windows.Forms.ToolStripMenuItem("Hide to tray");
        hideItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(HideToTray));
        var exitItem = new System.Windows.Forms.ToolStripMenuItem("Exit Hotspot Manager");
        exitItem.Click += (_, _) => Dispatcher.BeginInvoke(new Action(ExitFromTray));
        menu.Items.Add(openItem);
        menu.Items.Add(hideItem);
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = _trayIconImage,
            Text = "Hotspot Manager",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => Dispatcher.BeginInvoke(new Action(ShowFromTray));
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!_reallyClosing)
        {
            // Closing the window keeps the app and its background services alive.
            e.Cancel = true;
            HideToTray();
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
            _trayIcon.BalloonTipTitle = "Hotspot Manager";
            _trayIcon.BalloonTipText = "The app is still running in the notification area. Choose Exit to stop background monitoring.";
            _trayIcon.ShowBalloonTip(1800);
        }
    }

    private void ShowFromTray()
    {
        ShowInTaskbar = true;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void ExitFromTray()
    {
        _reallyClosing = true;
        if (_trayIcon != null) _trayIcon.Visible = false;
        Close();
    }

    private void CleanupForExit()
    {
        if (_exitCleanupCompleted) return;
        _exitCleanupCompleted = true;

        try { _quotaTimer.Stop(); } catch { }
        try { _deviceRefreshTimer.Stop(); } catch { }
        try { _trafficMonitor?.Dispose(); } catch { }
        _trafficMonitor = null;

        try
        {
            if (_databaseReady)
            {
                _database.CloseAllOpenSessions("APPLICATION_EXIT");
                _database.RecordEvent(null, "APPLICATION_EXIT", "Hotspot Manager exited from the notification area.");
            }
        }
        catch { }

        if (_trayIcon != null)
        {
            try { _trayIcon.Visible = false; } catch { }
            try { _trayIcon.Dispose(); } catch { }
            _trayIcon = null;
        }
        try { _trayIconImage?.Dispose(); } catch { }
        _trayIconImage = null;
    }

    private void LoadEngineSettings()
    {
        try
        {
            if (File.Exists(_engineSettingsPath))
                _engineSettings = JsonSerializer.Deserialize<EngineSettings>(File.ReadAllText(_engineSettingsPath)) ?? new EngineSettings();
        }
        catch { _engineSettings = new EngineSettings(); }

        PrimaryDnsBox.Text = _engineSettings.PrimaryDns;
        SecondaryDnsBox.Text = _engineSettings.SecondaryDns;
    }

    private async void SaveDns_Click(object sender, RoutedEventArgs e)
    {
        var primary = PrimaryDnsBox.Text.Trim();
        var secondary = SecondaryDnsBox.Text.Trim();
        if (!IPAddress.TryParse(primary, out _))
        {
            DnsStatusText.Text = "Enter a valid primary DNS IP address.";
            DnsStatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
            PrimaryDnsBox.BorderBrush = System.Windows.Media.Brushes.IndianRed;
            return;
        }
        if (!string.IsNullOrWhiteSpace(secondary) && !IPAddress.TryParse(secondary, out _))
        {
            DnsStatusText.Text = "Secondary DNS must be a valid IP address or empty.";
            DnsStatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
            SecondaryDnsBox.BorderBrush = System.Windows.Media.Brushes.IndianRed;
            return;
        }
        if (_selectedAdapter is null)
        {
            DnsStatusText.Text = "Select an internet adapter and click 'Use selected source' first.";
            DnsStatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
            return;
        }

        var dnsServers = new[] { primary, secondary }.Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        var alias = _selectedAdapter.Name.Replace("'", "''");
        var addresses = string.Join(", ", dnsServers.Select(x => "'" + x.Replace("'", "''") + "'"));
        var ps = $"$ErrorActionPreference='Stop'; Set-DnsClientServerAddress -InterfaceAlias '{alias}' -ServerAddresses @({addresses}); exit 0";
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(ps));

        try
        {
            DnsStatusText.Text = "Applying DNS to " + _selectedAdapter.Name + "…";
            DnsStatusText.Foreground = System.Windows.Media.Brushes.Gold;
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var process = new Process { StartInfo = psi };
            process.Start();
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            if (process.ExitCode != 0)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(stderr) ? (stdout.Trim().Length > 0 ? stdout.Trim() : "PowerShell returned exit code " + process.ExitCode) : stderr.Trim());

            _engineSettings = new EngineSettings { PrimaryDns = primary, SecondaryDns = secondary };
            Directory.CreateDirectory(IOPath.GetDirectoryName(_engineSettingsPath)!);
            File.WriteAllText(_engineSettingsPath, JsonSerializer.Serialize(_engineSettings, new JsonSerializerOptions { WriteIndented = true }));
            DnsStatusText.Text = "DNS applied to " + _selectedAdapter.Name + ". Windows hotspot clients may use the Windows ICS DNS proxy; verify on a client.";
            DnsStatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
            if (_databaseReady) _database.RecordEvent(null, "DNS_APPLIED", $"DNS servers {string.Join(", ", dnsServers)} applied to adapter '{_selectedAdapter.Name}'. Client propagation is not guaranteed by this action.");
            PrimaryDnsBox.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(55, 65, 81));
            SecondaryDnsBox.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(55, 65, 81));
        }
        catch (Exception ex)
        {
            DnsStatusText.Text = "DNS apply failed: " + ex.Message;
            DnsStatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
        }
    }

    private void RefreshAdapters_Click(object sender, RoutedEventArgs e) => RefreshAdapters();

    private void RefreshAdapters()
    {
        var previousId = (AdapterSelector.SelectedItem as AdapterRow)?.Id;
        var previousTargetId = (TargetAdapterSelector.SelectedItem as AdapterRow)?.Id;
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
                    var ipv4 = properties.UnicastAddresses
                        .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "—";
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
            else if (modeSelected == 1)
            {
                targetChoice = (previousTarget != null && IsEthernetAdapter(previousTarget) ? previousTarget : null)
                    ?? _targetAdapters.FirstOrDefault(a => IsEthernetAdapter(a) && !SameAdapterId(a.Id, selectedSource?.Id ?? ""));
            }
            else
            {
                // For Wi-Fi Hotspot mode, prefer the real physical Wi-Fi adapter—not
                // Microsoft's Wi-Fi Direct virtual interface which often shows Down/169.254.*.
                targetChoice = previousTarget != null && !IsEthernetAdapter(previousTarget) && IsSelectableTargetAdapter(previousTarget)
                    ? previousTarget
                    : _targetAdapters.FirstOrDefault(IsWirelessAdapter)
                      ?? _targetAdapters.FirstOrDefault(a => !IsEthernetAdapter(a) && !IsWifiDirectVirtualAdapter(a))
                      ?? _targetAdapters.FirstOrDefault(a => IsEthernetAdapter(a) && !SameAdapterId(a.Id, selectedSource?.Id ?? ""));
            }
            TargetAdapterSelector.SelectedItem = targetChoice;

            if (!outputWasActive && TargetAdapterSelector.SelectedItem is AdapterRow chosenTarget)
            {
                if (IsEthernetAdapter(chosenTarget)) OutputModeCombo.SelectedIndex = 1;
                else if (IsWirelessAdapter(chosenTarget)) OutputModeCombo.SelectedIndex = 0;
            }
        }
        finally
        {
            _refreshingAdapters = false;
            _suppressTargetModeSync = false;
        }

        if (AdapterSelector.SelectedItem is AdapterRow selected)
        {
            _selectedAdapter = selected;
            AdapterDetailsText.Text = BuildAdapterDetails(selected);
            AdapterStatusText.Text = selected.Name;
            AdapterStatusText.Foreground = IsUsableInternetSource(selected)
                ? System.Windows.Media.Brushes.LightGreen : System.Windows.Media.Brushes.Gold;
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
        !IsWifiDirectVirtualAdapter(adapter) &&
        !adapter.NetworkType.Equals("Loopback", StringComparison.OrdinalIgnoreCase) &&
        !adapter.Name.Equals("Loopback Pseudo-Interface 1", StringComparison.OrdinalIgnoreCase);


    private static bool IsEthernetAdapter(AdapterRow? adapter)
    {
        if (adapter == null || IsWifiDirectVirtualAdapter(adapter)) return false;
        return adapter.NetworkType.Equals("Ethernet", StringComparison.OrdinalIgnoreCase) ||
               adapter.Name.Contains("Ethernet", StringComparison.OrdinalIgnoreCase) ||
               adapter.Name.Equals("LAN", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsWirelessAdapter(AdapterRow? adapter)
    {
        // The Wi-Fi Direct virtual adapters also report Wireless80211. Exclude them so
        // the target picker chooses the physical Intel Wi-Fi adapter instead.
        if (adapter == null || IsWifiDirectVirtualAdapter(adapter)) return false;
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

        return HotspotStatusText?.Text.Contains("Windows Hotspot: ON", StringComparison.OrdinalIgnoreCase) == true;
    }

    private void SelectAdapter_Click(object sender, RoutedEventArgs e)
    {
        if (AdapterSelector.SelectedItem is not AdapterRow row)
        {
            AdapterWarningText.Visibility = Visibility.Visible;
            AdapterSelector.BorderBrush = System.Windows.Media.Brushes.IndianRed;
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
                AdapterDetailsText.Text = BuildAdapterDetails(suggested);
                AdapterStatusText.Text = suggested.Name;
                AdapterStatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
                AdapterWarningText.Visibility = Visibility.Visible;
                AdapterWarningText.Text = $"'{row.Name}' has no IPv4 default gateway and may be a local/ICS output adapter. Switched to '{suggested.Name}', which has gateway {suggested.DefaultGatewayIPv4}. Click Set as source to confirm.";
                RoutingStatusText.Text = AdapterWarningText.Text;
                UpdateRoutingSummary();
                UpdateHomeDashboard();
                return;
            }
            AdapterWarningText.Visibility = Visibility.Visible;
            AdapterWarningText.Text = $"'{row.Name}' is not a usable Internet source because it is down, has no IPv4 address, or has no IPv4 default gateway. Choose the adapter connected to the router/upstream network.";
            ThemedMessageDialog.Show(AdapterWarningText.Text, "Adapter is not an Internet source", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _selectedAdapter = row;
        _sourceSelectionExplicit = true;
        _tetheringManager = null;
        AdapterWarningText.Visibility = Visibility.Collapsed;
        AdapterWarningText.Text = "Select an internet adapter above, then click 'Set as source'.";
        AdapterSelector.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(55, 65, 81));
        SelectedAdapterText.Text = row.Name;
        AdapterDetailsText.Text = BuildAdapterDetails(row);
        AdapterStatusText.Text = row.Name;
        AdapterStatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
        HotspotStatusText.Text = "Internet source selected";
        HotspotStatusText.Foreground = System.Windows.Media.Brushes.Gold;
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

    private async void StartHotspot_Click(object sender, RoutedEventArgs e)
    {
        if (_ethernetSharingActive)
        {
            ThemedMessageDialog.Show("Ethernet sharing is active. Stop Ethernet sharing before starting the Wi-Fi hotspot; Windows ICS and Mobile Hotspot may conflict.", "Output already active", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (AdapterSelector.SelectedItem is AdapterRow selected) _selectedAdapter = selected;
        if (_selectedAdapter == null)
        {
            AdapterWarningText.Visibility = Visibility.Visible;
            ThemedMessageDialog.Show("Select the internet source adapter first.", "No source selected", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (IsTargetEthernetSelected())
        {
            ThemedMessageDialog.Show("The target adapter is Ethernet, so Wi-Fi Hotspot controls are disabled for this route. Choose a wireless/non-Ethernet target for Wi-Fi Hotspot, or use Ethernet Sharing (ICS) to distribute Internet over the cable.", "Ethernet target selected", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!IsUsableInternetSource(_selectedAdapter))
        {
            var candidate = FindPreferredInternetSourceAdapter();
            var detail = candidate == null
                ? $"The selected source '{_selectedAdapter.Name}' has no IPv4 default gateway (current IP: {_selectedAdapter.IPv4}). No alternative internet adapter with a gateway was found."
                : $"The selected source '{_selectedAdapter.Name}' has no IPv4 default gateway (current IP: {_selectedAdapter.IPv4}). Your likely internet source is '{candidate.Name}' ({candidate.IPv4}, gateway {candidate.DefaultGatewayIPv4}). Select it and click Set as source first.";
            RoutingStatusText.Text = detail;
            ThemedMessageDialog.Show(detail, "Invalid Internet source", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _sourceSelectionExplicit = true;
        var ssid = SsidBox.Text.Trim();
        var password = PasswordBox.Password;
        if (string.IsNullOrWhiteSpace(ssid) || ssid.Length > 32)
        {
            ThemedMessageDialog.Show("The network name must contain between 1 and 32 characters.", "Invalid network name", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (password.Length < 8 || password.Length > 63)
        {
            PasswordWarningText.Visibility = Visibility.Visible;
            return;
        }

        try
        {
            StartHotspotButton.IsEnabled = false;
            StopHotspotButton.IsEnabled = false;
            HotspotStatusText.Text = "Starting Windows hotspot…";
            HotspotStatusText.Foreground = System.Windows.Media.Brushes.Gold;
            _tetheringManager ??= CreateManagerForAdapter(_selectedAdapter);
            var config = _tetheringManager.GetCurrentAccessPointConfiguration();
            config.Ssid = ssid;
            config.Passphrase = password;
            await _tetheringManager.ConfigureAccessPointAsync(config);
            var result = await _tetheringManager.StartTetheringAsync();

            if (result.Status != TetheringOperationStatus.Success && result.Status != TetheringOperationStatus.AlreadyOn)
            {
                HotspotStatusText.Text = $"Failed: {result.Status}";
                ThemedMessageDialog.Show($"Windows could not start the hotspot.\nStatus: {result.Status}\n{result.AdditionalErrorMessage}", "Hotspot could not start", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _quotaState.HotspotSessionKey = Guid.NewGuid().ToString("N");
            EnsureDeviceQuotaPeriods(saveWhenChanged: true);
            _quotaState.TotalUsedBytes = 0;
            _quotaStopRequested = false;
            _trafficEngine.ResetSession();
            SaveQuotaState();
            UpdateQuotaStatus("Windows internet sharing started.");
            if (_databaseReady) _database.RecordEvent(null, "HOTSPOT_STARTED", $"Windows Mobile Hotspot started (SSID: {ssid}).");
            HotspotStatusText.Text = "Windows Hotspot: ON";
            HotspotStatusText.Foreground = System.Windows.Media.Brushes.LightGreen;

            try
            {
                await RefreshWebsiteBlockRulesAsync(applyToMonitor: false);
                _trafficMonitor?.Dispose();
                _trafficMonitor = new L2HotspotTrafficMonitor();
                _trafficMonitor.SetBlockedWebsiteAddresses(_resolvedBlockedWebsiteAddresses);
                _trafficMonitor.DeviceQuotaReached += TrafficMonitor_DeviceQuotaReached;
                _trafficMonitor.TotalQuotaReached += TrafficMonitor_TotalQuotaReached;
                _trafficMonitor.SiteVisitDetected += TrafficMonitor_SiteVisitDetected;
                _trafficMonitor.SetTotalQuota((long)QuotaToBytes(_quotaState.TotalQuotaGb, "GB"), true);
                _trafficMonitor.ResetSession();
                _trafficMonitor.Start();
                await RefreshWebsiteBlockRulesAsync();
                _lastMeterSampleUtc = DateTime.UtcNow;
                TrafficEngineStatusText.Text = _trafficMonitor.Status;
                TrafficEngineStatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
            }
            catch (Exception meterError)
            {
                _trafficMonitor?.Dispose();
                _trafficMonitor = null;
                TrafficEngineStatusText.Text = "Packet meter: OFF";
                TrafficEngineStatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
                ThemedMessageDialog.Show(
                    "The Windows hotspot is ON, but the per-device meter/block engine could not start.\n\n" +
                    meterError.Message + "\n\nRun Scripts\\Diagnose-Npcap.cmd to check DLLs and driver services. " +
                    "If Npcap was just installed, restart Windows, then launch the app as Administrator.",
                    "Traffic engine unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            RefreshDevices_Click(this, new RoutedEventArgs());
            if (_trafficMonitor?.IsRunning == true)
                UpdateQuotaStatus("Traffic monitoring started. Review device usage to confirm traffic is being counted.");
        }
        catch (Exception ex)
        {
            HotspotStatusText.Text = "Hotspot error";
            ThemedMessageDialog.Show($"Could not start Windows hotspot.\n\n{ex.Message}", "Hotspot error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            UpdateRoutingModeControls();
            UpdateRoutingSummary();
        }
    }

    private async void StopHotspot_Click(object sender, RoutedEventArgs e)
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

    private async Task StopHotspotInternalAsync(string reason)
    {
        try
        {
            StopHotspotButton.IsEnabled = false;
            if (_tetheringManager != null && _tetheringManager.TetheringOperationalState == TetheringOperationalState.On)
                await _tetheringManager.StopTetheringAsync();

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
            _lastDiscoveredClients.Clear();
            _previousOnlineMacs.Clear();
            _devices.Clear();
            LoadManagementDeviceRows(new List<DiscoveredClient>());
            DeviceCountText.Text = "0 devices";
            UpdateHomeDashboard();
            TrafficEngineStatusText.Text = "Packet meter: OFF";
            TrafficEngineStatusText.Foreground = System.Windows.Media.Brushes.Gray;
            HotspotStatusText.Text = "Windows Hotspot: OFF";
            HotspotStatusText.Foreground = System.Windows.Media.Brushes.Orange;
            UpdateQuotaStatus(reason);
        }
        catch (Exception ex)
        {
            ThemedMessageDialog.Show($"Could not stop Windows hotspot.\n\n{ex.Message}", "Hotspot error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            UpdateRoutingModeControls();
            UpdateRoutingSummary();
        }
    }

    private void RefreshDevices_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var found = DiscoverConnectedHotspotClients();
            var selectedConnectedMac = (DevicesGrid.SelectedItem as DeviceRow)?.MacAddress;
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
                    ShowQuotaNotification("New device connected", $"{name} connected to your hotspot.\nIP address: {displayIp}");
                }
            }

            _devices.Clear();
            foreach (var client in found)
            {
                var snapshot = EnsureDeviceSnapshot(client.MacAddress);
                var displayIp = client.IpAddresses.FirstOrDefault(ip => IPAddress.TryParse(ip, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetwork)
                    ?? client.IpAddresses.FirstOrDefault() ?? "—";
                savedByMac.TryGetValue(client.MacAddress, out var saved);
                var alias = saved?.UserAlias ?? "";
                var detectedName = !string.IsNullOrWhiteSpace(client.DeviceName) ? client.DeviceName : saved?.DetectedName ?? "";
                _devices.Add(new DeviceRow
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
                    InternetEnabled = snapshot.InternetEnabled && !snapshot.QuotaExceeded,
                    CanControlInternet = _trafficMonitor?.IsRunning == true,
                    QuotaExceeded = snapshot.QuotaExceeded,
                    QuotaText = FormatQuota(snapshot),
                    DownloadLimitMbps = snapshot.DownloadLimitMbps,
                    UploadLimitMbps = snapshot.UploadLimitMbps
                });
            }

            _previousOnlineMacs.Clear();
            foreach (var mac in currentMacs) _previousOnlineMacs.Add(mac);
            _hasCompletedInitialDeviceScan = true;
            if (!string.IsNullOrWhiteSpace(selectedConnectedMac))
                DevicesGrid.SelectedItem = _devices.FirstOrDefault(d => d.MacAddress.Equals(selectedConnectedMac, StringComparison.OrdinalIgnoreCase));
            DeviceCountText.Text = $"{_devices.Count} devices";
            UpdateHomeDashboard();
            HotspotStatusText.ToolTip = _devices.Count == 0
                ? (_ethernetSharingActive
                    ? "No wired clients were found in the target adapter's ARP table. Connect the client and generate traffic, then refresh."
                    : "Windows did not report any connected hotspot clients.")
                : (_ethernetSharingActive
                    ? $"ARP found {_devices.Count} potential wired client(s) on the target adapter."
                    : $"Windows reports {_devices.Count} connected hotspot client(s).");
            SyncMonitorClientsAndPolicies();
            DevicesGrid.Items.Refresh();
            LoadManagementDeviceRows(found);
        }
        catch (Exception ex)
        {
            // Keep the last successful client snapshot in memory if a temporary Windows query fails.
            HotspotStatusText.ToolTip = $"Could not refresh connected clients: {ex.Message}";
            ManagementStatusText.Text = $"Refresh failed: {ex.Message}";
        }
    }

    private void MainTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, MainTabControl) || HotspotContentGrid is null || DevicesContentGrid is null || ReportsContentGrid is null || WebsiteBlockingContentGrid is null) return;
        var selected = MainTabControl.SelectedIndex;
        HomeContentGrid.Visibility = selected == 0 ? Visibility.Visible : Visibility.Collapsed;
        HotspotContentGrid.Visibility = selected == 1 ? Visibility.Visible : Visibility.Collapsed;
        DevicesContentGrid.Visibility = selected == 2 ? Visibility.Visible : Visibility.Collapsed;
        ReportsContentGrid.Visibility = selected == 3 ? Visibility.Visible : Visibility.Collapsed;
        WebsiteBlockingContentGrid.Visibility = selected == 4 ? Visibility.Visible : Visibility.Collapsed;
        if (selected == 0) UpdateHomeDashboard(forceChartRefresh: true);
        else if (selected == 2)
        {
            _allDevicesView?.Refresh();
            UpdateManagementSummary();
        }
        else if (selected == 3) RefreshReportsData();
        else if (selected == 4) _ = RefreshWebsiteBlockRulesAsync();
    }

    private void GoToRouting_Click(object sender, RoutedEventArgs e) => MainTabControl.SelectedIndex = 1;
    private void GoToDevices_Click(object sender, RoutedEventArgs e) => MainTabControl.SelectedIndex = 2;
    private void GoToReports_Click(object sender, RoutedEventArgs e) => MainTabControl.SelectedIndex = 3;

    private void UpdateHomeDashboard(bool forceChartRefresh = false)
    {
        if (HomeConnectedCountText == null) return;
        var connected = _devices.Count(d => d.IsOnline);
        HomeConnectedCountText.Text = connected.ToString();
        HomeMonthlyUsageText.Text = FormatUsage(Math.Max(0, _quotaState.MonthlyUsedBytes));
        HomeSourceText.Text = (AdapterSelector?.SelectedItem as AdapterRow)?.Name ?? _selectedAdapter?.Name ?? "Not selected";
        var target = TargetAdapterSelector?.SelectedItem as AdapterRow;
        HomeTargetText.Text = target == null ? "Not selected" : $"{target.Name} • {target.NetworkType} • {target.Status} • {target.IPv4}";
        HomeHotspotStatusText.Text = HotspotStatusText?.Text ?? "Status unknown";
        HomeTrafficStatusText.Text = TrafficEngineStatusText?.Text ?? "Not started";
        HomeRoutingStatusText.Text = OutputModeCombo?.SelectedIndex switch
        {
            0 => "Wi-Fi hotspot",
            1 => _ethernetSharingActive ? "Ethernet sharing ON" : "Ethernet ICS (not active)",
            _ => "Not configured"
        };
        HomeOutputModeText.Text = OutputModeCombo?.SelectedIndex switch
        {
            0 => "Wi-Fi Hotspot",
            1 => _ethernetSharingActive ? "Ethernet Sharing (ICS) • active" : "Ethernet Sharing (ICS) • select adapters to begin",
            _ => "Choose a routing mode in Routing"
        };
        HomeConnectedDevicesGrid?.Items.Refresh();
        HomeConnectedDevicesEmptyText.Visibility = connected == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (_databaseReady && (forceChartRefresh || DateTime.UtcNow - _lastHomeChartsRefreshUtc >= TimeSpan.FromSeconds(30)))
        {
            RefreshHomeChartData();
            _lastHomeChartsRefreshUtc = DateTime.UtcNow;
            DrawHomeDailyUsageChart();
            DrawHomeDeviceTrafficChart();
        }
    }

    private void HomeChartsCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        DrawHomeDailyUsageChart();
        DrawHomeDeviceTrafficChart();
    }

    private void RefreshHomeChartData()
    {
        _homeDailyUsagePoints.Clear();
        var today = DateTime.Today;
        for (var dayOffset = 6; dayOffset >= 0; dayOffset--)
        {
            var date = today.AddDays(-dayOffset);
            var usage = _database.GetUsageForLocalDay(date);
            _homeDailyUsagePoints.Add(new HomeDailyUsagePoint
            {
                Date = date,
                DownloadBytes = Math.Max(0, usage.DownloadBytes),
                UploadBytes = Math.Max(0, usage.UploadBytes)
            });
        }

        _homeDeviceTrafficSeries.Clear();
        var deviceUsage = _database.GetUsageByDevice(days: 7)
            .Where(d => d.TotalBytes > 0 && !string.IsNullOrWhiteSpace(d.MacAddress))
            .Take(5)
            .ToList();
        var palette = new[]
        {
            Color.FromRgb(59, 130, 246), Color.FromRgb(52, 211, 153),
            Color.FromRgb(192, 132, 252), Color.FromRgb(251, 191, 36),
            Color.FromRgb(244, 114, 182)
        };
        var nowLocal = DateTime.Now;
        var currentHour = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day, nowLocal.Hour, 0, 0);
        var hours = Enumerable.Range(0, 24).Select(i => currentHour.AddHours(i - 23)).ToList();
        for (var index = 0; index < deviceUsage.Count; index++)
        {
            var item = deviceUsage[index];
            var hourlyRows = _database.GetHourlyUsage(hours: 24, deviceMac: item.MacAddress);
            var map = hourlyRows.GroupBy(row => new DateTime(row.HourLocal.Year, row.HourLocal.Month, row.HourLocal.Day, row.HourLocal.Hour, 0, 0))
                .ToDictionary(group => group.Key, group => group.Last().TotalBytes);
            var points = hours.Select(hour => (hour, map.GetValueOrDefault(hour))).ToList();
            _homeDeviceTrafficSeries.Add(new HomeDeviceTrafficSeries
            {
                DeviceName = string.IsNullOrWhiteSpace(item.DeviceName) ? item.MacAddress : item.DeviceName,
                MacAddress = item.MacAddress,
                Color = palette[index % palette.Length],
                Points = points
            });
        }

        HomeDeviceTrafficLegend.Children.Clear();
        foreach (var series in _homeDeviceTrafficSeries)
        {
            var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 4), ToolTip = series.MacAddress };
            legend.Children.Add(new System.Windows.Shapes.Rectangle { Width = 9, Height = 9, Fill = new SolidColorBrush(series.Color), Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
            legend.Children.Add(new TextBlock { Text = series.DeviceName.Length > 22 ? series.DeviceName[..22] + "…" : series.DeviceName, Foreground = new SolidColorBrush(Color.FromRgb(209, 213, 219)), FontSize = 10, VerticalAlignment = VerticalAlignment.Center });
            HomeDeviceTrafficLegend.Children.Add(legend);
        }
    }

    private void DrawHomeDailyUsageChart()
    {
        if (HomeDailyUsageCanvas is null || HomeDailyUsageEmptyText is null) return;
        var canvas = HomeDailyUsageCanvas;
        canvas.Children.Clear();
        var width = canvas.ActualWidth;
        var height = canvas.ActualHeight;
        if (width < 100 || height < 80) return;
        var maxTotal = _homeDailyUsagePoints.Count == 0 ? 0 : _homeDailyUsagePoints.Max(p => p.TotalBytes);
        if (maxTotal <= 0)
        {
            HomeDailyUsageEmptyText.Visibility = Visibility.Visible;
            return;
        }
        HomeDailyUsageEmptyText.Visibility = Visibility.Collapsed;
        const double left = 45, right = 8, top = 8, bottom = 30;
        var plotWidth = Math.Max(20, width - left - right);
        var plotHeight = Math.Max(20, height - top - bottom);
        var downloadBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
        var uploadBrush = new SolidColorBrush(Color.FromRgb(52, 211, 153));
        for (var i = 0; i <= 4; i++)
        {
            var y = top + plotHeight * i / 4d;
            canvas.Children.Add(new System.Windows.Shapes.Line { X1 = left, X2 = width - right, Y1 = y, Y2 = y, Stroke = new SolidColorBrush(Color.FromRgb(55, 65, 81)), StrokeThickness = 1 });
            var value = maxTotal * (4 - i) / 4d;
            var label = new TextBlock { Text = FormatUsage((long)value), FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175)) };
            Canvas.SetLeft(label, 0); Canvas.SetTop(label, Math.Max(0, y - 7)); canvas.Children.Add(label);
        }
        var step = plotWidth / Math.Max(1, _homeDailyUsagePoints.Count);
        var barWidth = Math.Min(34, step * 0.52);
        foreach (var (point, index) in _homeDailyUsagePoints.Select((point, index) => (point, index)))
        {
            var x = left + index * step + (step - barWidth) / 2;
            var downHeight = plotHeight * point.DownloadBytes / maxTotal;
            var upHeight = plotHeight * point.UploadBytes / maxTotal;
            if (downHeight > 0)
            {
                var bar = new System.Windows.Shapes.Rectangle { Width = barWidth, Height = downHeight, Fill = downloadBrush, ToolTip = $"{point.Date:ddd, dd MMM}\nDownload: {FormatUsage(point.DownloadBytes)}\nUpload: {FormatUsage(point.UploadBytes)}\nTotal: {FormatUsage(point.TotalBytes)}" };
                Canvas.SetLeft(bar, x); Canvas.SetTop(bar, top + plotHeight - downHeight); canvas.Children.Add(bar);
            }
            if (upHeight > 0)
            {
                var bar = new System.Windows.Shapes.Rectangle { Width = barWidth, Height = upHeight, Fill = uploadBrush, ToolTip = $"{point.Date:ddd, dd MMM}\nDownload: {FormatUsage(point.DownloadBytes)}\nUpload: {FormatUsage(point.UploadBytes)}\nTotal: {FormatUsage(point.TotalBytes)}" };
                Canvas.SetLeft(bar, x); Canvas.SetTop(bar, top + plotHeight - downHeight - upHeight); canvas.Children.Add(bar);
            }
            var label = new TextBlock { Text = point.Date.ToString("dd/MM", System.Globalization.CultureInfo.CurrentCulture), FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175)) };
            Canvas.SetLeft(label, x - 5); Canvas.SetTop(label, top + plotHeight + 5); canvas.Children.Add(label);
        }
    }

    private void DrawHomeDeviceTrafficChart()
    {
        if (HomeDeviceTrafficCanvas is null || HomeDeviceTrafficEmptyText is null) return;
        var canvas = HomeDeviceTrafficCanvas;
        canvas.Children.Clear();
        var width = canvas.ActualWidth;
        var height = canvas.ActualHeight;
        if (width < 100 || height < 80) return;
        var maxValue = _homeDeviceTrafficSeries.SelectMany(s => s.Points).Select(p => p.Bytes).DefaultIfEmpty(0).Max();
        if (maxValue <= 0 || _homeDeviceTrafficSeries.Count == 0)
        {
            HomeDeviceTrafficEmptyText.Visibility = Visibility.Visible;
            return;
        }
        HomeDeviceTrafficEmptyText.Visibility = Visibility.Collapsed;
        const double left = 42, right = 8, top = 8, bottom = 28;
        var plotWidth = Math.Max(20, width - left - right);
        var plotHeight = Math.Max(20, height - top - bottom);
        for (var i = 0; i <= 4; i++)
        {
            var y = top + plotHeight * i / 4d;
            canvas.Children.Add(new System.Windows.Shapes.Line { X1 = left, X2 = width - right, Y1 = y, Y2 = y, Stroke = new SolidColorBrush(Color.FromRgb(55, 65, 81)), StrokeThickness = 1 });
            var label = new TextBlock { Text = FormatUsage((long)(maxValue * (4 - i) / 4d)), FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175)) };
            Canvas.SetLeft(label, 0); Canvas.SetTop(label, Math.Max(0, y - 7)); canvas.Children.Add(label);
        }
        var hourCount = _homeDeviceTrafficSeries.Max(s => s.Points.Count);
        var step = plotWidth / Math.Max(1, hourCount - 1);
        foreach (var series in _homeDeviceTrafficSeries)
        {
            var points = new PointCollection();
            for (var index = 0; index < series.Points.Count; index++)
            {
                var x = left + index * step;
                var y = top + plotHeight - (plotHeight * series.Points[index].Bytes / maxValue);
                points.Add(new Point(x, y));
            }
            if (points.Count >= 2)
                canvas.Children.Add(new System.Windows.Shapes.Polyline { Points = points, Stroke = new SolidColorBrush(series.Color), StrokeThickness = 2, ToolTip = series.DeviceName, SnapsToDevicePixels = true });
        }
        for (var i = 0; i < hourCount; i += 4)
        {
            if (_homeDeviceTrafficSeries.Count == 0 || i >= _homeDeviceTrafficSeries[0].Points.Count) continue;
            var label = new TextBlock { Text = _homeDeviceTrafficSeries[0].Points[i].Hour.ToString("HH:mm"), FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175)) };
            Canvas.SetLeft(label, Math.Max(left, left + i * step - 12)); Canvas.SetTop(label, top + plotHeight + 5); canvas.Children.Add(label);
        }
    }

    private void UpdateRoutingSummary()
    {
        if (RoutingSourceSummaryText == null) return;
        var source = AdapterSelector?.SelectedItem as AdapterRow;
        var target = TargetAdapterSelector?.SelectedItem as AdapterRow;
        RoutingSourceSummaryText.Text = source == null ? "Not selected" : $"{source.Name} • {source.Status} • {source.IPv4}";
        RoutingTargetSummaryText.Text = OutputModeCombo?.SelectedIndex == 0
            ? "Windows Wi-Fi Hotspot • Managed by Windows"
            : target == null ? "Not selected" : $"{target.Name} • {target.NetworkType} • {target.Status} • {target.IPv4}";
        UpdateRoutingModeControls();
    }

    private void OutputModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RoutingStatusText == null || OutputModeCombo == null) return;
        if (!_refreshingAdapters && !_suppressTargetModeSync && !_ethernetSharingActive && !IsWifiHotspotActive())
        {
            var target = TargetAdapterSelector?.SelectedItem as AdapterRow;
            if (OutputModeCombo.SelectedIndex == 0 && IsEthernetAdapter(target))
            {
                var wireless = _targetAdapters.FirstOrDefault(a => IsWirelessAdapter(a));
                if (wireless != null)
                {
                    _suppressTargetModeSync = true;
                    try { TargetAdapterSelector.SelectedItem = wireless; }
                    finally { _suppressTargetModeSync = false; }
                }
            }
            else if (OutputModeCombo.SelectedIndex == 1 && target != null && !IsEthernetAdapter(target))
            {
                var ethernet = _targetAdapters.FirstOrDefault(a => IsEthernetAdapter(a) && !SameAdapterId(a.Id, (AdapterSelector.SelectedItem as AdapterRow)?.Id ?? ""));
                if (ethernet != null)
                {
                    _suppressTargetModeSync = true;
                    try { TargetAdapterSelector.SelectedItem = ethernet; }
                    finally { _suppressTargetModeSync = false; }
                }
            }
        }
        RoutingStatusText.Text = OutputModeCombo.SelectedIndex switch
        {
            0 => _ethernetSharingActive
                ? "Stop Ethernet Sharing before starting Wi-Fi Hotspot."
                : IsTargetEthernetSelected()
                    ? "Ethernet target selected. Choose a Wi-Fi adapter or switch to Ethernet Sharing."
                    : "Wi-Fi Hotspot mode is selected.",
            1 => _ethernetSharingActive
                ? "Ethernet Sharing is active. Keep Hotspot Manager running for device monitoring and quotas."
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
        var icsModeSelected = OutputModeCombo.SelectedIndex == 1;
        var targetIsEthernet = IsTargetEthernetSelected();
        var outputActive = _ethernetSharingActive || wifiHotspotActive;
        var showEthernetControls = icsModeSelected || _ethernetSharingActive;
        var selectedSourceForRoute = AdapterSelector.SelectedItem as AdapterRow;
        var selectedTargetForRoute = TargetAdapterSelector.SelectedItem as AdapterRow;
        // Windows manages the Wi-Fi Hotspot virtual target; only the source must be usable in this mode.
        var routePairValid = wifiModeSelected
            ? IsUsableInternetSource(selectedSourceForRoute)
            : selectedSourceForRoute != null && selectedTargetForRoute != null &&
              !selectedSourceForRoute.Id.Equals(selectedTargetForRoute.Id, StringComparison.OrdinalIgnoreCase) &&
              IsUsableInternetSource(selectedSourceForRoute);
        var icsTargetValid = TargetAdapterSelector.SelectedItem is AdapterRow targetAdapter && IsEthernetAdapter(targetAdapter);
        var hotspotControlsAvailable = !targetIsEthernet && !_ethernetSharingActive;

        EthernetSharingControlsPanel.Visibility = showEthernetControls ? Visibility.Visible : Visibility.Collapsed;
        StartEthernetSharingButton.IsEnabled = icsModeSelected && icsTargetValid && routePairValid && !_ethernetSharingActive && !wifiHotspotActive;
        StopEthernetSharingButton.IsEnabled = _ethernetSharingActive;

        // A running output locks selectors. While idle, target selection remains available;
        // choosing Ethernet switches to ICS, and choosing Wi-Fi switches to Windows Hotspot.
        OutputModeCombo.IsEnabled = !outputActive;
        AdapterSelector.IsEnabled = !outputActive;
        TargetAdapterSelector.IsEnabled = !outputActive;
        ApplyRoutingSelectionButton.IsEnabled = !outputActive;

        WifiHotspotOutputPanel.IsEnabled = hotspotControlsAvailable;
        StartHotspotButton.IsEnabled = hotspotControlsAvailable && !wifiHotspotActive && IsUsableInternetSource(selectedSourceForRoute);
        StopHotspotButton.IsEnabled = !targetIsEthernet && !_ethernetSharingActive && wifiHotspotActive;

        // Active Stop buttons are red; inactive Stop buttons stay dark.
        var stopRed = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#B91C1C"));
        var darkButton = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1F2937"));
        StopHotspotButton.Background = wifiHotspotActive ? stopRed : darkButton;
        StopHotspotButton.BorderBrush = wifiHotspotActive ? stopRed : new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#374151"));
        StopEthernetSharingButton.Background = _ethernetSharingActive ? stopRed : darkButton;
        StopEthernetSharingButton.BorderBrush = _ethernetSharingActive ? stopRed : new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#374151"));

        if (_ethernetSharingActive)
        {
            EthernetSharingStatusText.Text = $"ETHERNET SHARING: ON • {FindAdapterById(_icsSourceAdapterId)?.Name ?? "source"} → {FindAdapterById(_icsTargetAdapterId)?.Name ?? "target"}";
            EthernetSharingStatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
        }
        else if (icsModeSelected)
        {
            EthernetSharingStatusText.Text = wifiHotspotActive
                ? "Stop Windows Wi-Fi Hotspot before starting Ethernet sharing."
                : "ICS is not active. Start sharing to enable the selected source → target route.";
            EthernetSharingStatusText.Foreground = System.Windows.Media.Brushes.Gold;
        }

        if (TargetModeHintText != null)
            TargetModeHintText.Text = targetIsEthernet
                ? "Ethernet target selected. Use Ethernet Sharing (ICS) for cable output."
                : wifiModeSelected
                    ? "Windows manages the Wi-Fi Hotspot network."
                    : icsModeSelected
                        ? "Choose an Ethernet target for Ethernet Sharing (ICS)."
                        : "Select the appropriate output mode for the target adapter.";

        if (icsModeSelected && !targetIsEthernet && !_ethernetSharingActive)
            EthernetSharingStatusText.Text = "Choose an Ethernet target before starting Ethernet sharing.";
        if (wifiModeSelected && targetIsEthernet && !wifiHotspotActive && !_ethernetSharingActive)
            RoutingStatusText.Text = "Ethernet target selected. Choose a Wi-Fi adapter or switch to Ethernet Sharing.";
    }

    private async void StartEthernetSharing_Click(object sender, RoutedEventArgs e)
    {
        if (OutputModeCombo.SelectedIndex != 1)
        {
            ThemedMessageDialog.Show("Select Ethernet Sharing (ICS) as the output mode first.", "Select Ethernet output", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var source = AdapterSelector.SelectedItem as AdapterRow;
        var target = TargetAdapterSelector.SelectedItem as AdapterRow;
        if (source == null || target == null)
        {
            ThemedMessageDialog.Show("Select both the source adapter (Internet input) and the target adapter (cable/output).", "Select adapters", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (source.Id.Equals(target.Id, StringComparison.OrdinalIgnoreCase))
        {
            ThemedMessageDialog.Show("Source and target must be different network adapters.", "Invalid routing pair", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!IsUsableInternetSource(source))
        {
            var candidate = FindPreferredInternetSourceAdapter();
            var suggestion = candidate == null ? "No alternative adapter with an IPv4 default gateway was found." : $"Likely internet source: {candidate.Name} ({candidate.IPv4}, gateway {candidate.DefaultGatewayIPv4}).";
            ThemedMessageDialog.Show($"The selected source adapter '{source.Name}' is not a usable upstream source. It must be Up, have an IPv4 address, and have an IPv4 default gateway. The address 192.168.137.1 is commonly assigned to an ICS private/target adapter, not the upstream source.\n\n{suggestion}", "Invalid Internet source", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!IsEthernetAdapter(target))
        {
            ThemedMessageDialog.Show($"Ethernet Sharing (ICS) requires an Ethernet/USB-Ethernet target. The selected target '{target.Name}' is {target.NetworkType}. Choose an Ethernet target or switch the target selection to a Wi-Fi adapter for Windows Hotspot mode.", "Invalid Ethernet target", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (_ethernetSharingActive)
        {
            ThemedMessageDialog.Show("Ethernet sharing is already active.", "Already active", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // Do not let two Windows sharing engines fight over ICS. If we cannot query the
        // tethering state for the selected profile, stop safely rather than assuming it is off.
        try
        {
            var manager = CreateManagerForAdapter(source);
            if (manager.TetheringOperationalState == TetheringOperationalState.On)
            {
                ThemedMessageDialog.Show("Windows Mobile Hotspot is currently ON. Stop it first, then start Ethernet sharing. Windows ICS is shared system-wide and the two output modes can conflict.", "Stop Wi-Fi hotspot first", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        catch (Exception ex)
        {
            ThemedMessageDialog.Show("I couldn't reliably confirm that Windows Mobile Hotspot is off for the selected source. For safety, turn Mobile Hotspot off in Windows, then retry.\n\n" + ex.Message, "Hotspot state unknown", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _sourceSelectionExplicit = true;
        var confirm = ThemedMessageDialog.Show(
            $"Enable Windows Internet Connection Sharing?\n\nSource (Internet): {source.Name}\nTarget (private/output): {target.Name}\n\nFor a cable, the target is usually Ethernet or USB Ethernet. Selecting a Wi-Fi adapter here does not create a Wi-Fi access point by itself. Windows may assign a private IPv4 address to the target adapter and change how it gets its IP/DNS. Stop sharing here when finished. Keep Hotspot Manager open for per-device metering, quotas and blocking. Existing unrelated ICS sharing will not be disabled automatically.",
            "Confirm Ethernet sharing", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        StartEthernetSharingButton.IsEnabled = false;
        RoutingStatusText.Text = $"Enabling ICS: {source.Name} → {target.Name}…";
        try
        {
            var result = _icsSharingService.Start(source, target);
            _icsSourceAdapterId = source.Id;
            _icsTargetAdapterId = target.Id;
            _ethernetSharingActive = true;
            _selectedAdapter = source;
            _tetheringManager = null;

            if (_databaseReady)
                _database.RecordEvent(null, result.WasAlreadyActive ? "ETHERNET_SHARING_ATTACHED" : "ETHERNET_SHARING_STARTED", result.Message);

            // ICS can change the private adapter's IP configuration, so refresh first and
            // then capture the selected target interface explicitly instead of guessing the hotspot NIC.
            RefreshAdapters();
            await Task.Delay(1200);
            RefreshAdapters();

            _quotaState.HotspotSessionKey = Guid.NewGuid().ToString("N");
            EnsureDeviceQuotaPeriods(saveWhenChanged: true);
            _quotaState.TotalUsedBytes = 0;
            _quotaStopRequested = false;
            _trafficEngine.ResetSession();
            SaveQuotaState();

            try
            {
                await RefreshWebsiteBlockRulesAsync(applyToMonitor: false);
                _trafficMonitor?.Dispose();
                _trafficMonitor = new L2HotspotTrafficMonitor();
                _trafficMonitor.SetBlockedWebsiteAddresses(_resolvedBlockedWebsiteAddresses);
                _trafficMonitor.DeviceQuotaReached += TrafficMonitor_DeviceQuotaReached;
                _trafficMonitor.TotalQuotaReached += TrafficMonitor_TotalQuotaReached;
                _trafficMonitor.SiteVisitDetected += TrafficMonitor_SiteVisitDetected;
                _trafficMonitor.SetTotalQuota((long)QuotaToBytes(_quotaState.TotalQuotaGb, "GB"), true);
                _trafficMonitor.ResetSession();
                var liveTarget = TargetAdapterSelector.SelectedItem as AdapterRow
                    ?? FindAdapterById(_icsTargetAdapterId) ?? target;
                _trafficMonitor.Start(liveTarget.Id);
                await RefreshWebsiteBlockRulesAsync();
                _lastMeterSampleUtc = DateTime.UtcNow;
                TrafficEngineStatusText.Text = _trafficMonitor.Status;
                TrafficEngineStatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
                HotspotStatusText.Text = "Ethernet Sharing: ON";
                HotspotStatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
                RefreshDevices_Click(this, new RoutedEventArgs());
                SyncMonitorClientsAndPolicies();
                UpdateQuotaStatus("Ethernet sharing started; verify client traffic and quota enforcement on the wired target.");
            }
            catch (Exception meterError)
            {
                _trafficMonitor?.Dispose();
                _trafficMonitor = null;
                TrafficEngineStatusText.Text = "Packet meter: OFF";
                TrafficEngineStatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
                ThemedMessageDialog.Show(
                    "ICS is enabled, but the Ethernet client meter/block engine could not start. Internet sharing may work, but per-device quotas and blocking will not be enforced until the meter starts.\n\n" + meterError.Message,
                    "Ethernet traffic engine unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            RoutingStatusText.Text = result.Message;
            EthernetSharingStatusText.Text = result.Message;
            EthernetSharingStatusText.Foreground = System.Windows.Media.Brushes.LightGreen;
            UpdateRoutingModeControls();
            UpdateRoutingSummary();
            UpdateHomeDashboard();
        }
        catch (Exception ex)
        {
            RoutingStatusText.Text = "Ethernet sharing failed: " + ex.Message;
            EthernetSharingStatusText.Text = RoutingStatusText.Text;
            EthernetSharingStatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
            ThemedMessageDialog.Show("Could not enable Ethernet sharing. No unrelated ICS connection was intentionally changed.\n\n" + ex.Message, "Ethernet sharing failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { UpdateRoutingModeControls(); }
    }

    private async void StopEthernetSharing_Click(object sender, RoutedEventArgs e)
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

    private async Task StopEthernetSharingInternalAsync(string reason)
    {
        if (!_ethernetSharingActive) return;
        var source = FindAdapterById(_icsSourceAdapterId);
        var target = FindAdapterById(_icsTargetAdapterId);
        if (source == null || target == null)
        {
            RoutingStatusText.Text = "Cannot stop ICS safely because one of the selected adapters is no longer available. Refresh adapters and select the original pair.";
            return;
        }
        StopEthernetSharingButton.IsEnabled = false;
        try
        {
            var result = _icsSharingService.Stop(source, target);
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
            _previousOnlineMacs.Clear();
            _lastDiscoveredClients.Clear();
            _devices.Clear();
            LoadManagementDeviceRows(new List<DiscoveredClient>());
            _ethernetSharingActive = false;
            _icsSourceAdapterId = null;
            _icsTargetAdapterId = null;
            HotspotStatusText.Text = "Ethernet Sharing: OFF";
            HotspotStatusText.Foreground = System.Windows.Media.Brushes.Orange;
            TrafficEngineStatusText.Text = "Packet meter: OFF";
            TrafficEngineStatusText.Foreground = System.Windows.Media.Brushes.Gray;
            if (_databaseReady)
            {
                _database.CloseAllOpenSessions(reason);
                _database.RecordEvent(null, "ETHERNET_SHARING_STOPPED", reason + " " + result);
            }
            RoutingStatusText.Text = result;
            EthernetSharingStatusText.Text = result;
            EthernetSharingStatusText.Foreground = System.Windows.Media.Brushes.Gold;
            DeviceCountText.Text = "0 devices";
            await Task.Delay(600);
            RefreshAdapters();
            UpdateQuotaStatus(reason);
            UpdateRoutingModeControls();
            UpdateRoutingSummary();
            UpdateHomeDashboard();
        }
        catch (Exception ex)
        {
            RoutingStatusText.Text = "Could not stop Ethernet sharing: " + ex.Message;
            EthernetSharingStatusText.Text = RoutingStatusText.Text;
            EthernetSharingStatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
            ThemedMessageDialog.Show("Windows could not stop ICS. Its current state may still be active.\n\n" + ex.Message, "Stop Ethernet sharing failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { UpdateRoutingModeControls(); }
    }

    private AdapterRow? FindAdapterById(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : _adapters.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private void ApplyRoutingSelection_Click(object sender, RoutedEventArgs e)
    {
        if (_ethernetSharingActive)
        {
            RoutingStatusText.Text = "Stop Ethernet sharing before changing the source, target, or output mode.";
            return;
        }
        var source = AdapterSelector.SelectedItem as AdapterRow;
        var target = TargetAdapterSelector.SelectedItem as AdapterRow;
        var needsTarget = OutputModeCombo.SelectedIndex != 0;
        if (source == null || (needsTarget && target == null))
        {
            RoutingStatusText.Text = needsTarget ? "Select both a source and target adapter." : "Select an internet source adapter.";
            return;
        }
        if (needsTarget && target != null && source.Id.Equals(target.Id, StringComparison.OrdinalIgnoreCase))
        {
            RoutingStatusText.Text = "Source and target cannot be the same adapter. Choose a different target.";
            return;
        }
        if (OutputModeCombo.SelectedIndex == 1 && !IsEthernetAdapter(target))
        {
            RoutingStatusText.Text = "Ethernet Sharing (ICS) requires an Ethernet/USB-Ethernet target.";
            return;
        }
        if (OutputModeCombo.SelectedIndex == 0)
        {
            SelectAdapter_Click(sender, e);
            RoutingStatusText.Text = $"Internet source set to {source.Name}.";
        }
        else
        {
            RoutingStatusText.Text = $"Selected route: {source.Name} → {target!.Name}. Start Ethernet sharing to activate it.";
        }
        UpdateRoutingSummary();
        UpdateHomeDashboard();
    }

    private void ReportsTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, ReportsTabs) || ReportExportTypeCombo is null) return;
        // Keep export type aligned with the active report tab; charts default to usage by device.
        var index = ReportsTabs.SelectedIndex;
        if (index >= 0 && index <= 3) ReportExportTypeCombo.SelectedIndex = index;
        else if (index == 4) ReportExportTypeCombo.SelectedIndex = 4;
        PopulateReportValueFilter();
        ReloadDateSensitiveReportData();
        ApplyReportFilters();
    }

    private void RefreshManagementDevices_Click(object sender, RoutedEventArgs e) =>
        RefreshDevices_Click(sender, e);

    private void DeviceSearchBox_TextChanged(object sender, TextChangedEventArgs e) =>
        _allDevicesView?.Refresh();

    private void DeviceFilterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox && _allDevicesView != null) _allDevicesView.Refresh();
    }

    private bool FilterManagementDevice(object item)
    {
        if (item is not DeviceRow device) return false;
        var search = DeviceSearchBox?.Text?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(search) &&
            !(device.DeviceType.Contains(search, StringComparison.OrdinalIgnoreCase) ||
              device.IpAddress.Contains(search, StringComparison.OrdinalIgnoreCase) ||
              device.MacAddress.Contains(search, StringComparison.OrdinalIgnoreCase) ||
              device.DetectedName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
              device.UserAlias.Contains(search, StringComparison.OrdinalIgnoreCase)))
            return false;

        var filter = (DeviceFilterComboBox?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "All devices";
        return filter switch
        {
            "Connected" => device.IsOnline,
            "Not connected" => !device.IsOnline,
            "Internet ON" => device.InternetEnabled,
            "Internet OFF" => !device.InternetEnabled,
            "Quota exceeded" => _trafficEngine.GetDevice(device.MacAddress)?.QuotaExceeded == true,
            _ => true
        };
    }

    private void LoadManagementDeviceRows(IReadOnlyList<DiscoveredClient> connectedClients)
    {
        if (!_databaseReady) return;
        var selectedManagementMac = (AllDevicesGrid.SelectedItem as DeviceRow)?.MacAddress;
        var liveByMac = connectedClients.ToDictionary(c => c.MacAddress, StringComparer.OrdinalIgnoreCase);
        var persisted = _database.GetDevices();
        _allDevices.Clear();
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
            saved.QuotaText = FormatQuotaForDevice(snapshot, saved.MacAddress);
            saved.QuotaExceeded = snapshot.QuotaExceeded;
            saved.InternetEnabled = snapshot.InternetEnabled && !snapshot.QuotaExceeded;
            saved.CanControlInternet = meterOn;
            saved.DownloadLimitMbps = snapshot.DownloadLimitMbps;
            saved.UploadLimitMbps = snapshot.UploadLimitMbps;
            _allDevices.Add(saved);
        }

        _allDevicesView?.Refresh();
        if (!string.IsNullOrWhiteSpace(selectedManagementMac))
        {
            var restoredSelection = _allDevices.FirstOrDefault(d => d.MacAddress.Equals(selectedManagementMac, StringComparison.OrdinalIgnoreCase));
            if (restoredSelection != null && (_allDevicesView?.Contains(restoredSelection) ?? true))
                AllDevicesGrid.SelectedItem = restoredSelection;
        }
        UpdateManagementSummary();
    }

    private void UpdateManagementSummary()
    {
        if (ManagementDeviceCountText == null) return;
        var connected = _allDevices.Count(d => d.IsOnline);
        ManagementDeviceCountText.Text = $"{_allDevices.Count} devices • {connected} connected";
    }

    private void AllDevicesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AllDevicesGrid.SelectedItem is not DeviceRow device)
        {
            ManagementDetailsText.Text = "Select a device to view its first/last seen dates, connection count, and usage details.";
            if (ResetDeviceSessionButton != null) ResetDeviceSessionButton.IsEnabled = false;
            return;
        }
        if (ResetDeviceSessionButton != null) ResetDeviceSessionButton.IsEnabled = true;
        var snapshot = _trafficEngine.GetDevice(device.MacAddress);
        ManagementDetailsText.Text =
            $"{device.DeviceType} • {device.StatusText} • MAC {device.MacAddress} • First seen: {device.FirstSeenText} • Last seen: {device.LastSeenText} • Connections: {device.ConnectionCount} • Download total: {device.DownloadTotalText} • Upload total: {device.UploadTotalText} • Quota cycle: {GetDeviceQuotaPeriod(device.MacAddress)} ({FormatUsage(_quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(device.MacAddress))} used) • Policy: {(snapshot?.QuotaExceeded == true ? "QUOTA EXCEEDED" : device.InternetEnabled ? "INTERNET ON" : "INTERNET OFF")}";
        if (_quotaState.DeviceQuotas.TryGetValue(device.MacAddress, out var quotaValue))
        {
            ManagementDeviceQuotaBox.Text = quotaValue.ToString("0.###", System.Globalization.CultureInfo.CurrentCulture);
            var unit = _quotaState.DeviceQuotaUnits.TryGetValue(device.MacAddress, out var savedUnit) ? savedUnit : "MB";
            ManagementDeviceQuotaUnitCombo.SelectedIndex = string.Equals(unit, "GB", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }
        else
        {
            ManagementDeviceQuotaBox.Text = "50";
            ManagementDeviceQuotaUnitCombo.SelectedIndex = 0;
        }
        var period = GetDeviceQuotaPeriod(device.MacAddress);
        ManagementQuotaPeriodCombo.SelectedIndex = period switch
        {
            "Daily" => 1,
            "Weekly" => 2,
            "Monthly" => 3,
            _ => 0
        };
        ManagementDownloadLimitBox.Text = (snapshot?.DownloadLimitMbps ?? 0).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
        ManagementUploadLimitBox.Text = (snapshot?.UploadLimitMbps ?? 0).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
    }

    private void DeleteSelectedDevice_Click(object sender, RoutedEventArgs e)
    {
        if (AllDevicesGrid.SelectedItem is not DeviceRow device)
        {
            ManagementStatusText.Text = "Select a device in the Devices table first.";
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

        try
        {
            // Clear the temporary WFP block first so deleting an OFF/limited device does not leave it blocked.
            if (_trafficMonitor?.IsRunning == true)
                _trafficMonitor.SetDevicePolicy(device.MacAddress, internetEnabled: true, quotaBytes: 0, quotaEnabled: false);

            _database.DeleteDevice(device.MacAddress);
            _quotaState.DeviceQuotas.Remove(device.MacAddress);
            _quotaState.DeviceQuotaUnits.Remove(device.MacAddress);
            _quotaState.DeviceQuotaPeriods.Remove(device.MacAddress);
            _quotaState.DeviceQuotaPeriodUsedBytes.Remove(device.MacAddress);
            _quotaState.DeviceQuotaPeriodKeys.Remove(device.MacAddress);
            _quotaState.DeviceQuotaWarningsShown.Remove(device.MacAddress);
            SaveQuotaState();
            _trafficEngine.RemoveDevice(device.MacAddress);

            for (var i = _devices.Count - 1; i >= 0; i--)
                if (_devices[i].MacAddress.Equals(device.MacAddress, StringComparison.OrdinalIgnoreCase)) _devices.RemoveAt(i);
            for (var i = _allDevices.Count - 1; i >= 0; i--)
                if (_allDevices[i].MacAddress.Equals(device.MacAddress, StringComparison.OrdinalIgnoreCase)) _allDevices.RemoveAt(i);

            _allDevicesView?.Refresh();
            ManagementDetailsText.Text = "Select a device to view its details.";
            ResetDeviceSessionButton.IsEnabled = false;
            ManagementStatusText.Text = currentlyConnected
                ? "Saved record deleted. Because the device is still connected, it may return as a fresh record on the next scan."
                : "Device record and saved per-device data deleted.";
            UpdateManagementSummary();
            UpdateQuotaStatus();
        }
        catch (Exception ex)
        {
            ManagementStatusText.Text = "Could not delete device: " + ex.Message;
            ThemedMessageDialog.Show("The device record could not be fully deleted.\n\n" + ex.Message,
                "Delete failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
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

        try
        {
            // Remove temporary WFP block/limit state for known devices before discarding local policy records.
            if (_trafficMonitor?.IsRunning == true)
            {
                foreach (var snapshot in _trafficEngine.Devices.ToArray())
                    _trafficMonitor.SetDevicePolicy(snapshot.DeviceKey, internetEnabled: true, quotaBytes: 0, quotaEnabled: false);
            }

            _database.DeleteAllDevices();
            _quotaState.DeviceQuotas.Clear();
            _quotaState.DeviceQuotaUnits.Clear();
            _quotaState.DeviceQuotaPeriods.Clear();
            _quotaState.DeviceQuotaPeriodUsedBytes.Clear();
            _quotaState.DeviceQuotaPeriodKeys.Clear();
            _quotaState.DeviceQuotaWarningsShown.Clear();
            SaveQuotaState();
            _trafficEngine.ClearDevices();

            _allDevices.Clear();
            _allDevicesView?.Refresh();
            // Keep the live Hotspot tab intact; active clients can be rediscovered and saved as new records.
            ManagementDetailsText.Text = "Device history cleared. Connected devices may be added again as fresh records.";
            ResetDeviceSessionButton.IsEnabled = false;
            ManagementStatusText.Text = connectedCount > 0
                ? "All saved device records cleared. Connected clients may return on the next scan."
                : "All saved device records, per-device quotas, and per-device metering history cleared.";
            UpdateManagementSummary();
            UpdateDeviceRowsFromEngine();
            UpdateQuotaStatus();
        }
        catch (Exception ex)
        {
            ManagementStatusText.Text = "Could not clear device records: " + ex.Message;
            ThemedMessageDialog.Show("Device records could not be fully cleared.\n\n" + ex.Message,
                "Clear all failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RenameManagementDevice_Click(object sender, RoutedEventArgs e)
    {
        if (AllDevicesGrid.SelectedItem is not DeviceRow device)
        {
            ManagementStatusText.Text = "Select a device first.";
            return;
        }
        var dialog = new RenameDeviceWindow(device.MacAddress, device.UserAlias) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        try
        {
            _database.SaveDeviceName(device.MacAddress, dialog.DeviceName);
            _database.RecordEvent(device.MacAddress, "DEVICE_RENAMED", $"Device alias set to '{dialog.DeviceName}'.");
            LoadManagementDeviceRows(_lastDiscoveredClients.Select(c => new DiscoveredClient(c.MacAddress, c.IpAddresses, string.Empty)).ToList());
            RefreshDevices_Click(this, new RoutedEventArgs());
            ManagementStatusText.Text = $"Saved device name for {device.MacAddress}.";
        }
        catch (Exception ex)
        {
            ManagementStatusText.Text = "Could not save device name: " + ex.Message;
        }
    }

    private sealed record DiscoveredClient(string MacAddress, IReadOnlyList<string> IpAddresses, string DeviceName);

    private List<DiscoveredClient> DiscoverConnectedHotspotClients()
    {
        if (_ethernetSharingActive)
            return DiscoverEthernetIcsClients(TargetAdapterSelector.SelectedItem as AdapterRow ?? FindAdapterById(_icsTargetAdapterId));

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
        return results.GroupBy(x => x.MacAddress, StringComparer.OrdinalIgnoreCase).Select(g =>
            new DiscoveredClient(g.Key,
                g.SelectMany(c => c.IpAddresses).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                g.Select(c => c.DeviceName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? string.Empty)).ToList();
    }

    private List<DiscoveredClient> DiscoverEthernetIcsClients(AdapterRow? targetAdapter)
    {
        if (targetAdapter == null) return new List<DiscoveredClient>();
        var nic = NetworkInterface.GetAllNetworkInterfaces()
            .FirstOrDefault(n => n.Id.Equals(targetAdapter.Id, StringComparison.OrdinalIgnoreCase));
        if (nic == null || nic.OperationalStatus != OperationalStatus.Up)
            return new List<DiscoveredClient>();
        var unicast = nic.GetIPProperties().UnicastAddresses
            .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
        if (unicast == null) return new List<DiscoveredClient>();
        var localAddress = unicast.Address;
        var prefix = Math.Clamp((int)unicast.PrefixLength, 1, 30);
        uint mask = uint.MaxValue << (32 - prefix);
        uint network = ToUInt32(localAddress) & mask;

        var psi = new ProcessStartInfo
        {
            FileName = "arp.exe", Arguments = $"-a -N {localAddress}", UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        using var process = Process.Start(psi);
        if (process == null) return new List<DiscoveredClient>();
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(3000)) { try { process.Kill(); } catch { } return new List<DiscoveredClient>(); }
        var regex = new Regex(@"^\s*(\d{1,3}(?:\.\d{1,3}){3})\s+([0-9a-fA-F-]{17})\s+(?:dynamic|static)\s*$",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);
        var clients = new List<DiscoveredClient>();
        foreach (Match match in regex.Matches(output))
        {
            if (!IPAddress.TryParse(match.Groups[1].Value, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork) continue;
            if ((ToUInt32(ip) & mask) != network || ip.Equals(localAddress)) continue;
            var octets = ip.GetAddressBytes();
            if (octets[3] == 0 || octets[3] == 255) continue;
            var mac = match.Groups[2].Value.Replace('-', ':').ToUpperInvariant();
            if (!IsValidUnicastMac(mac)) continue;
            clients.Add(new DiscoveredClient(mac, new[] { ip.ToString() }, string.Empty));
        }
        return clients.GroupBy(c => c.MacAddress, StringComparer.OrdinalIgnoreCase)
            .Select(g => new DiscoveredClient(g.Key, g.SelectMany(c => c.IpAddresses).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), string.Empty))
            .ToList();
    }

    private static uint ToUInt32(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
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
        var snapshot = _trafficEngine.GetDevice(mac);
        if (snapshot == null)
        {
            _trafficEngine.SetDeviceInternetEnabled(mac, true);
            snapshot = _trafficEngine.GetDevice(mac)!;
        }

        if (_quotaState.DeviceQuotas.TryGetValue(mac, out var legacyValue))
        {
            var unit = _quotaState.DeviceQuotaUnits.TryGetValue(mac, out var savedUnit) ? savedUnit : "GB";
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
        _trafficMonitor.SetClients(_lastDiscoveredClients);
        foreach (var snapshot in _trafficEngine.Devices)
        {
            var usedBytes = Math.Max(0, _quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(snapshot.DeviceKey));
            _trafficMonitor.SetDevicePolicy(snapshot.DeviceKey, snapshot.InternetEnabled, snapshot.QuotaBytes, snapshot.QuotaEnabled,
                snapshot.DownloadLimitMbps, snapshot.UploadLimitMbps, usedBytes);
        }
        _trafficMonitor.SetTotalQuota((long)QuotaToBytes(_quotaState.TotalQuotaGb, "GB"), true);
    }

    private void AdapterSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AdapterSelector.SelectedItem is not AdapterRow row) return;
        _selectedAdapter = row;
        _tetheringManager = null;
        AdapterWarningText.Visibility = Visibility.Collapsed;
        AdapterSelector.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(55, 65, 81));
        AdapterStatusText.Text = row.Name;
        AdapterStatusText.Foreground = IsUsableInternetSource(row)
            ? System.Windows.Media.Brushes.LightGreen : System.Windows.Media.Brushes.Gold;
        AdaptersGrid.SelectedItem = row;
        AdapterDetailsText.Text = BuildAdapterDetails(row);
        if (!IsUsableInternetSource(row))
        {
            AdapterWarningText.Visibility = Visibility.Visible;
            AdapterWarningText.Text = $"This adapter has no IPv4 default gateway (Gateway: {(row.HasDefaultGateway ? row.DefaultGatewayIPv4 : "none")}). For internet sharing, select the adapter connected to your router/upstream network.";
        }
        else
        {
            AdapterWarningText.Visibility = Visibility.Collapsed;
            AdapterWarningText.Text = "Select an internet adapter above, then click 'Set as source'.";
        }
        UpdateRoutingSummary();
        UpdateHomeDashboard();
    }

    private void TargetAdapterSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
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

    private async void ResetRouting_Click(object sender, RoutedEventArgs e)
    {
        var result = ThemedMessageDialog.Show(
            "Reset routing selections to the default Wi-Fi Hotspot mode? If a sharing service is currently active, it will be stopped first. Source selection will return to an adapter with an IPv4 default gateway where available. Existing Windows DNS settings will not be reverted automatically.",
            "Reset routing", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result != MessageBoxResult.Yes) return;

        if (_ethernetSharingActive)
        {
            await StopEthernetSharingInternalAsync("Ethernet sharing stopped by routing reset.");
            if (_ethernetSharingActive) return;
        }
        if (IsWifiHotspotActive())
        {
            await StopHotspotInternalAsync("Wi-Fi hotspot stopped by routing reset.");
            if (IsWifiHotspotActive()) return;
        }

        await Task.Delay(700);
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
            PasswordBox.Password = "20012001";
        }
        finally { _suppressTargetModeSync = false; }

        _selectedAdapter = source;
        _sourceSelectionExplicit = false;
        _tetheringManager = null;
        if (source != null)
        {
            AdapterDetailsText.Text = BuildAdapterDetails(source);
            AdapterStatusText.Text = source.Name;
            AdapterStatusText.Foreground = IsUsableInternetSource(source)
                ? System.Windows.Media.Brushes.LightGreen : System.Windows.Media.Brushes.Gold;
        }
        HotspotStatusText.Text = "Ready — hotspot is off";
        HotspotStatusText.Foreground = System.Windows.Media.Brushes.Gold;
        RoutingStatusText.Text = "Routing selections reset to Wi-Fi Hotspot. Existing adapter DNS configuration was left unchanged.";
        UpdateRoutingModeControls();
        UpdateRoutingSummary();
        UpdateHomeDashboard();
    }

    private static decimal QuotaToBytes(decimal value, string unit) => value *
        (string.Equals(unit, "MB", StringComparison.OrdinalIgnoreCase) ? 1024m * 1024m : 1024m * 1024m * 1024m);

    private void SetTotalQuota_Click(object sender, RoutedEventArgs e)
    {
        if (!decimal.TryParse(TotalQuotaBox.Text, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.CurrentCulture, out var value) || value <= 0 || value > 100000000)
        {
            QuotaStatusText.Text = "Enter a valid total quota greater than zero.";
            return;
        }
        var unit = (TotalQuotaUnitCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "GB";
        _quotaState.TotalQuotaGb = QuotaToBytes(value, unit) / (1024m * 1024m * 1024m);
        _quotaStopRequested = false;
        _trafficEngine.SetTotalQuota((long)QuotaToBytes(value, unit), true);
        _trafficMonitor?.SetTotalQuota((long)QuotaToBytes(value, unit), true);
        SaveQuotaState();
        if (_databaseReady) _database.RecordEvent(null, "GLOBAL_QUOTA_CHANGED", $"Global hotspot quota set to {value:0.###} {unit}.");
        UpdateQuotaStatus($"Total quota set to {value:0.###} {unit}.");
    }

    private void SetDeviceQuota_Click(object sender, RoutedEventArgs e)
    {
        var managementSelected = MainTabControl.SelectedIndex == 2;
        var device = managementSelected ? AllDevicesGrid.SelectedItem as DeviceRow : DevicesGrid.SelectedItem as DeviceRow;
        if (device == null)
        {
            var message = "Select a device first. Connected and previously connected devices can both be managed from the Devices tab.";
            QuotaStatusText.Text = message;
            ManagementStatusText.Text = message;
            return;
        }
        var valueText = managementSelected ? ManagementDeviceQuotaBox.Text : DeviceQuotaBox.Text;
        if (!decimal.TryParse(valueText, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.CurrentCulture, out var value) || value <= 0 || value > 100000000)
        {
            var message = "Enter a valid device quota greater than zero.";
            QuotaStatusText.Text = message;
            ManagementStatusText.Text = message;
            return;
        }
        var unitCombo = managementSelected ? ManagementDeviceQuotaUnitCombo : DeviceQuotaUnitCombo;
        var unit = (unitCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "MB";
        var selectedPeriod = managementSelected ? GetSelectedManagementQuotaPeriod() : GetDeviceQuotaPeriod(device.MacAddress);
        var hadQuota = _quotaState.DeviceQuotas.ContainsKey(device.MacAddress);
        var previousPeriod = GetDeviceQuotaPeriod(device.MacAddress);
        var periodChanged = !hadQuota || !string.Equals(previousPeriod, selectedPeriod, StringComparison.OrdinalIgnoreCase);

        _quotaState.DeviceQuotas[device.MacAddress] = value;
        _quotaState.DeviceQuotaUnits[device.MacAddress] = unit;
        _quotaState.DeviceQuotaPeriods[device.MacAddress] = selectedPeriod;
        if (periodChanged)
        {
            // A new quota/cycle starts with its full allowance. Editing the size of the same cycle
            // retains already-consumed bytes; use Reset device session to explicitly rearm it.
            _quotaState.DeviceQuotaPeriodUsedBytes[device.MacAddress] = 0;
            _quotaState.DeviceQuotaPeriodKeys[device.MacAddress] = GetQuotaPeriodKey(selectedPeriod, DateTime.Now);
            _quotaState.DeviceQuotaWarningsShown.Remove(device.MacAddress);
            _trafficEngine.SetDeviceQuotaUsedBytes(device.MacAddress, 0);
            _trafficMonitor?.ResetDeviceQuotaUsage(device.MacAddress);
        }
        else
        {
            EnsureDeviceQuotaPeriods(saveWhenChanged: false);
        }
        _trafficEngine.SetDeviceQuota(device.MacAddress, (long)QuotaToBytes(value, unit), true);
        SaveQuotaState();
        if (_databaseReady) _database.RecordEvent(device.MacAddress, "QUOTA_CHANGED", $"Quota set to {value:0.###} {unit}, cycle {selectedPeriod}.");
        SyncMonitorClientsAndPolicies();
        UpdateDeviceRowsFromEngine();
        var status = $"Quota {value:0.###} {unit} saved for {device.DeviceType} ({selectedPeriod}). Alerts at 80% and 90%; automatic reset is enabled for periodic quotas.";
        QuotaStatusText.Text = status;
        ManagementStatusText.Text = status;
        if (managementSelected) LoadManagementDeviceRows(_lastDiscoveredClients.Select(c => new DiscoveredClient(c.MacAddress, c.IpAddresses, string.Empty)).ToList());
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
        _quotaState.DeviceQuotaPeriodUsedBytes[mac] = 0;
        _quotaState.DeviceQuotaWarningsShown.Remove(mac);
        _trafficEngine.SetDeviceQuotaUsedBytes(mac, 0);
        _trafficMonitor?.ResetDeviceQuotaUsage(mac);
        if (_databaseReady) _database.RecordEvent(mac, "QUOTA_CYCLE_RESET", $"Automatic {period.ToLowerInvariant()} quota cycle reset from '{savedKey}' to '{currentKey}'.");
    }

    private string GetSelectedManagementQuotaPeriod() =>
        (ManagementQuotaPeriodCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Session";

    private string GetDeviceQuotaPeriod(string mac)
    {
        if (!_quotaState.DeviceQuotaPeriods.TryGetValue(mac, out var period)) return "Session";
        return period.Trim().ToLowerInvariant() switch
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
    private bool EnsureDeviceQuotaPeriods(bool saveWhenChanged = false)
    {
        var now = DateTime.Now;
        var changed = false;
        var macs = _quotaState.DeviceQuotas.Keys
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
            ManagementStatusText.Text = "Select a device first.";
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
            "The selected device's session counter and current quota-cycle usage will be reset to zero, restoring its full assigned allowance. " +
            "Other devices and the global hotspot quota are not changed.",
            "Reset device session", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        _quotaState.DeviceQuotaPeriodUsedBytes[device.MacAddress] = 0;
        _quotaState.DeviceQuotaPeriodKeys[device.MacAddress] = GetQuotaPeriodKey(period, DateTime.Now);
        _quotaState.DeviceQuotaWarningsShown.Remove(device.MacAddress);
        _trafficEngine.ResetDeviceSession(device.MacAddress, resetQuotaUsage: true);
        _trafficMonitor?.ResetDeviceUsageCounters(device.MacAddress, resetQuotaUsage: true);
        SaveQuotaState();
        if (_databaseReady) _database.RecordEvent(device.MacAddress, "DEVICE_SESSION_RESET", $"Session and current {period} quota-cycle usage reset by user.");
        SyncMonitorClientsAndPolicies();
        UpdateDeviceRowsFromEngine();
        ManagementStatusText.Text = $"Session and {period.ToLowerInvariant()} quota usage reset for {device.DeviceType}. Full allowance restored.";
        QuotaStatusText.Text = ManagementStatusText.Text;
        LoadManagementDeviceRows(_lastDiscoveredClients.Select(c => new DiscoveredClient(c.MacAddress, c.IpAddresses, string.Empty)).ToList());
        AllDevicesGrid.SelectedItem = _allDevices.FirstOrDefault(d => d.MacAddress.Equals(device.MacAddress, StringComparison.OrdinalIgnoreCase));
    }

    private void ApplyDeviceBandwidth_Click(object sender, RoutedEventArgs e)
    {
        if (AllDevicesGrid.SelectedItem is not DeviceRow device)
        {
            ManagementStatusText.Text = "Select a device in the Devices tab first.";
            return;
        }

        if (!decimal.TryParse(ManagementDownloadLimitBox.Text, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.CurrentCulture, out var download) || download < 0 || download > 10000 ||
            !decimal.TryParse(ManagementUploadLimitBox.Text, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.CurrentCulture, out var upload) || upload < 0 || upload > 10000)
        {
            ManagementStatusText.Text = "Enter download and upload limits between 0 and 10000 Mbps. Use 0 for unlimited.";
            return;
        }

        try
        {
            _ = EnsureDeviceSnapshot(device.MacAddress);
            _trafficEngine.SetDeviceBandwidth(device.MacAddress, (double)download, (double)upload);
            if (_databaseReady) _database.RecordEvent(device.MacAddress, "BANDWIDTH_CHANGED", $"Download limit: {download:0.##} Mbps; upload limit: {upload:0.##} Mbps.");
            SyncMonitorClientsAndPolicies();
            UpdateDeviceRowsFromEngine();
            var downloadText = download == 0 ? "Unlimited" : $"{download:0.##} Mbps";
            var uploadText = upload == 0 ? "Unlimited" : $"{upload:0.##} Mbps";
            ManagementStatusText.Text = $"Bandwidth saved for {device.DeviceType}: download {downloadText}, upload {uploadText}." +
                (_trafficMonitor?.IsRunning == true ? " Traffic monitoring is active." : " Enforcement starts when traffic monitoring is running.");
        }
        catch (Exception ex)
        {
            ManagementStatusText.Text = "Could not set device bandwidth: " + ex.Message;
        }
    }

    private void ToggleDeviceInternet_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle || toggle.DataContext is not DeviceRow device) return;
        var snapshot = _trafficEngine.GetDevice(device.MacAddress);
        if (toggle.IsChecked == true && snapshot?.QuotaExceeded == true)
        {
            device.InternetEnabled = false;
            UpdateDeviceRowsFromEngine();
            var quotaMessage = $"{device.MacAddress} has reached its quota. Increase the quota before enabling its internet.";
            QuotaStatusText.Text = quotaMessage;
            ManagementStatusText.Text = quotaMessage;
            return;
        }
        var enabled = toggle.IsChecked == true;
        if (_databaseReady) _database.RecordEvent(device.MacAddress, enabled ? "INTERNET_ALLOWED" : "INTERNET_BLOCKED", enabled ? "Internet access enabled by user." : "Internet access blocked by user.");
        _trafficEngine.SetDeviceInternetEnabled(device.MacAddress, enabled);
        SyncMonitorClientsAndPolicies();
        device.InternetEnabled = enabled;
        var toggleStatus = enabled
            ? $"Internet enabled for {device.DeviceType} ({device.MacAddress})."
            : _trafficMonitor?.EnforcementError is null
                ? $"WFP accepted the MAC-level block request for {device.MacAddress}; verify Internet access is actually stopped. Wi-Fi association should remain unchanged."
                : $"Requested a block for {device.MacAddress}, but WFP reported: {_trafficMonitor.EnforcementError}";
        QuotaStatusText.Text = toggleStatus;
        ManagementStatusText.Text = toggleStatus;
        UpdateDeviceRowsFromEngine();
    }

    private void LoadQuotaState()
    {
        try
        {
            if (File.Exists(_quotaStatePath))
            {
                var loaded = JsonSerializer.Deserialize<QuotaState>(File.ReadAllText(_quotaStatePath));
                if (loaded != null)
                {
                    _quotaState = loaded;
                    _quotaState.DeviceQuotas ??= new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
                    _quotaState.DeviceQuotaUnits ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    _quotaState.DeviceQuotaPeriods ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    _quotaState.DeviceQuotaPeriodUsedBytes ??= new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                    _quotaState.DeviceQuotaPeriodKeys ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    _quotaState.DeviceQuotaWarningsShown ??= new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
                    _quotaState.HotspotSessionKey = string.IsNullOrWhiteSpace(_quotaState.HotspotSessionKey)
                        ? Guid.NewGuid().ToString("N") : _quotaState.HotspotSessionKey;
                }
            }
        }
        catch { _quotaState = new QuotaState(); }
        _quotaState.DeviceQuotas ??= new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        _quotaState.DeviceQuotaUnits ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _quotaState.DeviceQuotaPeriods ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _quotaState.DeviceQuotaPeriodUsedBytes ??= new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        _quotaState.DeviceQuotaPeriodKeys ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _quotaState.DeviceQuotaWarningsShown ??= new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(_quotaState.HotspotSessionKey))
            _quotaState.HotspotSessionKey = Guid.NewGuid().ToString("N");
    }

    private void EnsureCurrentMonthUsage(bool saveWhenChanged = false)
    {
        var currentMonth = DateTime.Now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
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
            _quotaState.MonthlyUsedBytes = 0;
            _quotaState.UsageMonthKey = currentMonth;
            changed = true;
            if (_databaseReady) _database.RecordEvent(null, "MONTHLY_USAGE_AUTO_RESET", $"Monthly usage summary automatically rolled from {previousMonth} to {currentMonth}.");
        }
        if (changed && saveWhenChanged) SaveQuotaState();
    }

    private void ResetMonthlyUsage_Click(object sender, RoutedEventArgs e)
    {
        EnsureCurrentMonthUsage(saveWhenChanged: true);
        var answer = ThemedMessageDialog.Show(
            $"Reset this month's saved total usage ({FormatUsage(_quotaState.MonthlyUsedBytes)}) to zero?\n\nThis only resets the monthly summary counter. It does not reset per-device lifetime totals or the active hotspot-session quota.",
            "Reset monthly usage", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        _quotaState.MonthlyUsedBytes = 0;
        _quotaState.UsageMonthKey = DateTime.Now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        SaveQuotaState();
        if (_databaseReady) _database.RecordEvent(null, "MONTHLY_USAGE_RESET", "Monthly global usage counter was manually reset.");
        UpdateMonthlyUsageFooter();
        ManagementStatusText.Text = "Monthly total usage counter reset to zero.";
        QuotaStatusText.Text = "Monthly summary reset. Per-device totals and session quotas were not changed.";
    }

    private void UpdateMonthlyUsageFooter()
    {
        LifetimeUsageFooter.Text = $"Monthly total usage (saved): {FormatUsage(_quotaState.MonthlyUsedBytes)}";
    }

    private void SaveQuotaState()
    {
        try
        {
            Directory.CreateDirectory(IOPath.GetDirectoryName(_quotaStatePath)!);
            File.WriteAllText(_quotaStatePath, JsonSerializer.Serialize(_quotaState, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { QuotaStatusText.Text = $"Could not save quota settings: {ex.Message}"; }
    }

    private void CheckDeviceQuotaWarnings()
    {
        foreach (var pair in _quotaState.DeviceQuotas.ToArray())
        {
            var mac = pair.Key;
            var quotaValue = pair.Value;
            var unit = _quotaState.DeviceQuotaUnits.TryGetValue(mac, out var savedUnit) ? savedUnit : "MB";
            var limitBytes = (long)QuotaToBytes(quotaValue, unit);
            if (limitBytes <= 0) continue;

            EnsureDeviceQuotaPeriodForMac(mac, DateTime.Now);
            var usedBytes = Math.Max(0, _quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(mac));
            var percent = usedBytes >= limitBytes ? 100 : (int)Math.Floor(usedBytes * 100d / limitBytes);
            if (!_quotaState.DeviceQuotaWarningsShown.TryGetValue(mac, out var shown) || shown == null)
            {
                shown = new List<int>();
                _quotaState.DeviceQuotaWarningsShown[mac] = shown;
            }

            var deviceName = _allDevices.FirstOrDefault(d => d.MacAddress.Equals(mac, StringComparison.OrdinalIgnoreCase))?.DeviceType
                ?? _devices.FirstOrDefault(d => d.MacAddress.Equals(mac, StringComparison.OrdinalIgnoreCase))?.DeviceType
                ?? mac;
            var period = GetDeviceQuotaPeriod(mac);

            // If a sample jumps across both warning points between UI ticks, show one useful 90% alert
            // rather than two overlapping toast windows.
            if (percent >= 90 && !shown.Contains(90))
            {
                if (!shown.Contains(80)) shown.Add(80);
                shown.Add(90);
                var alertMessage = $"{deviceName} has used {FormatUsage(usedBytes)} of {FormatUsage(limitBytes)} ({period}, {Math.Min(percent, 100)}%).";
                ShowQuotaNotification("Quota almost used", alertMessage);
                if (_databaseReady)
                {
                    _database.RecordQuotaAlert(mac, period, 90, usedBytes, limitBytes, alertMessage);
                    _database.RecordEvent(mac, "QUOTA_WARNING_90", alertMessage);
                }
                SaveQuotaState();
            }
            else if (percent >= 80 && !shown.Contains(80))
            {
                shown.Add(80);
                var alertMessage = $"{deviceName} has used 80% of its {period.ToLowerInvariant()} quota ({FormatUsage(usedBytes)} of {FormatUsage(limitBytes)}).";
                ShowQuotaNotification("Quota warning", alertMessage);
                if (_databaseReady)
                {
                    _database.RecordQuotaAlert(mac, period, 80, usedBytes, limitBytes, alertMessage);
                    _database.RecordEvent(mac, "QUOTA_WARNING_80", alertMessage);
                }
                SaveQuotaState();
            }
        }
    }

    private async void AddWebsiteBlockRule_Click(object sender, RoutedEventArgs e)
    {
        if (!_databaseReady)
        {
            WebsiteBlockStatusText.Text = "The settings database is not available.";
            return;
        }
        try
        {
            var domain = NormalizeWebsiteDomain(WebsiteDomainBox.Text);
            _database.AddWebsiteBlockRule(domain);
            WebsiteDomainBox.Clear();
            _database.RecordEvent(null, "WEBSITE_BLOCK_ADDED", $"Website block rule added for {domain}.");
            await RefreshWebsiteBlockRulesAsync();
        }
        catch (Exception ex)
        {
            WebsiteBlockStatusText.Text = "Could not add the website rule: " + ex.Message;
        }
    }

    private async void RefreshWebsiteBlockRules_Click(object sender, RoutedEventArgs e) => await RefreshWebsiteBlockRulesAsync();

    private async void WebsiteBlockToggle_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not WebsiteBlockRuleDisplayRow row || !_databaseReady) return;
        try
        {
            _database.SetWebsiteBlockRuleEnabled(row.Id, !row.IsEnabled);
            _database.RecordEvent(null, row.IsEnabled ? "WEBSITE_BLOCK_DISABLED" : "WEBSITE_BLOCK_ENABLED", $"Website block rule {(row.IsEnabled ? "disabled" : "enabled")} for {row.Domain}.");
            await RefreshWebsiteBlockRulesAsync();
        }
        catch (Exception ex) { WebsiteBlockStatusText.Text = "Could not update the rule: " + ex.Message; }
    }

    private async void DeleteWebsiteBlockRule_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not WebsiteBlockRuleDisplayRow row || !_databaseReady) return;
        var answer = ThemedMessageDialog.Show($"Remove the website block rule for {row.Domain}?", "Remove website rule", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        try
        {
            _database.DeleteWebsiteBlockRule(row.Id);
            _database.RecordEvent(null, "WEBSITE_BLOCK_REMOVED", $"Website block rule removed for {row.Domain}.");
            await RefreshWebsiteBlockRulesAsync();
        }
        catch (Exception ex) { WebsiteBlockStatusText.Text = "Could not remove the rule: " + ex.Message; }
    }

    private static string NormalizeWebsiteDomain(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) throw new ArgumentException("Enter a website domain, for example example.com.");
        var value = input.Trim();
        if (!value.Contains("://", StringComparison.Ordinal)) value = "https://" + value;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("Enter a domain such as example.com or a valid http/https URL.");
        var host = new System.Globalization.IdnMapping().GetAscii(uri.DnsSafeHost.TrimEnd('.')).ToLowerInvariant();
        if (IPAddress.TryParse(host, out _) || Uri.CheckHostName(host) != UriHostNameType.Dns || !host.Contains('.'))
            throw new ArgumentException("Enter a domain name, not an IP address or local hostname.");
        if (host.Length > 253 || host.Split('.').Any(label => label.Length is < 1 or > 63 || label.StartsWith('-') || label.EndsWith('-')))
            throw new ArgumentException("The domain name is not valid.");
        return host;
    }

    private async Task RefreshWebsiteBlockRulesAsync(bool applyToMonitor = true)
    {
        if (!_databaseReady || _websiteBlockRefreshInProgress) return;
        _websiteBlockRefreshInProgress = true;
        try
        {
            var rules = _database.GetWebsiteBlockRules();
            string? filterApplyError = null;
            var rows = new List<WebsiteBlockRuleDisplayRow>();
            var allBlockedAddresses = new HashSet<IPAddress>();

            foreach (var rule in rules)
            {
                var resolved = ParseCachedIpv4(rule.ResolvedIpv4Addresses);
                string status;
                if (rule.IsEnabled)
                {
                    try
                    {
                        var namesToResolve = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { rule.Domain };
                        if (!rule.Domain.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) namesToResolve.Add("www." + rule.Domain);
                        var fresh = new HashSet<IPAddress>();
                        foreach (var name in namesToResolve)
                        {
                            try
                            {
                                var addresses = await Dns.GetHostAddressesAsync(name);
                                foreach (var address in addresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork)) fresh.Add(address);
                            }
                            catch { /* retain cached addresses for this hostname when DNS temporarily fails */ }
                        }
                        if (fresh.Count > 0)
                        {
                            resolved = fresh;
                            _database.UpdateWebsiteBlockRuleResolvedAddresses(rule.Id, resolved.Select(a => a.ToString()));
                        }
                        status = resolved.Count > 0 ? $"Enabled · {resolved.Count} IPv4 address(es)" : "Enabled · waiting for DNS";
                    }
                    catch
                    {
                        status = resolved.Count > 0 ? $"Enabled · cached {resolved.Count} IPv4" : "Enabled · unresolved";
                    }
                    foreach (var address in resolved) allBlockedAddresses.Add(address);
                }
                else status = "Disabled";

                rows.Add(new WebsiteBlockRuleDisplayRow
                {
                    Id = rule.Id,
                    Domain = rule.Domain,
                    IsEnabled = rule.IsEnabled,
                    ResolvedAddresses = resolved.Count == 0 ? "—" : string.Join(", ", resolved.Select(a => a.ToString()).OrderBy(a => a, StringComparer.Ordinal)),
                    Status = status
                });
            }

            _resolvedBlockedWebsiteAddresses = allBlockedAddresses.ToArray();
            WebsiteBlockRulesGrid.ItemsSource = rows;
            if (applyToMonitor && _trafficMonitor != null)
            {
                try { _trafficMonitor.SetBlockedWebsiteAddresses(_resolvedBlockedWebsiteAddresses); }
                catch (Exception ex) { filterApplyError = ex.Message; }
            }

            _lastWebsiteBlockRefreshUtc = DateTime.UtcNow;
            var state = _trafficMonitor?.IsRunning == true ? "Traffic engine is running." : "Start the hotspot and traffic engine to enforce rules.";
            WebsiteBlockStatusText.Text = rules.Count == 0
                ? "No website rules yet. Add a domain above."
                : $"{rules.Count} rule(s) saved · {allBlockedAddresses.Count} IPv4 address(es) resolved · {state} IP-based filtering is best-effort.{(filterApplyError is null ? string.Empty : " Filter update error: " + filterApplyError)}";
        }
        catch (Exception ex)
        {
            WebsiteBlockStatusText.Text = "Could not refresh website rules: " + ex.Message;
        }
        finally { _websiteBlockRefreshInProgress = false; }
    }

    private static HashSet<IPAddress> ParseCachedIpv4(string? value)
    {
        var result = new HashSet<IPAddress>();
        if (string.IsNullOrWhiteSpace(value)) return result;
        foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (IPAddress.TryParse(part, out var address) && address.AddressFamily == AddressFamily.InterNetwork) result.Add(address);
        return result;
    }

    private void RefreshReports_Click(object sender, RoutedEventArgs e) => RefreshReportsData();

    private void RefreshReportsData()
    {
        if (!_databaseReady || SessionsReportGrid is null) return;
        try
        {
            // Keep source rows in memory so search/filter operations are immediate and CSV
            // exports use exactly the same filtered records shown in each report grid.
            _allSessionReportRows = _database.GetSessionReports(5000);
            _allEventReportRows = _database.GetEventReports(10000);
            _allSiteVisitReportRows = _database.GetSiteVisitReports(10000);
            _allQuotaAlertReportRows = _database.GetQuotaAlertReports(5000);
            _allUsageByDeviceReportRows = _database.GetUsageByDevice(30);
            _hourlyUsageReportRows = _database.GetHourlyUsage(24);
            PopulateReportDeviceFilter();
            PopulateReportValueFilter();
            ReloadDateSensitiveReportData();
            ApplyReportFilters();

            var todayLocalStart = DateTime.Now.Date;
            var todayUtcStart = todayLocalStart.ToUniversalTime();
            ReportSessionsCountText.Text = _database.GetSessionCountSince(todayUtcStart).ToString("N0");
            ReportEventsCountText.Text = _database.GetEventCountSince(todayUtcStart).ToString("N0");
            ReportSiteVisitsCountText.Text = _database.GetSiteVisitCountSince(todayUtcStart).ToString("N0");
            ReportQuotaAlertsCountText.Text = _database.GetQuotaAlertCountSince(todayUtcStart).ToString("N0");
            var dailyUsage = _database.GetUsageForLocalDay(DateTime.Today);
            ReportDailyUsageText.Text = FormatUsage(dailyUsage.DownloadBytes + dailyUsage.UploadBytes);
            ReportDailyUsageBreakdownText.Text = $"↓ {FormatUsage(dailyUsage.DownloadBytes)}  •  ↑ {FormatUsage(dailyUsage.UploadBytes)}";
            var topDomain = _database.GetTopDomains(days: 1, limit: 1).FirstOrDefault();
            ReportTopDomainText.Text = topDomain?.Domain ?? "No data yet";
            ReportTopDomainText.ToolTip = topDomain?.Domain ?? "No DNS observations today";
            ReportTopDomainCountText.Text = topDomain is null ? "No DNS observations today" : $"{topDomain.QueryCount:N0} DNS queries today";
            _lastReportsRefreshUtc = DateTime.UtcNow;
            DrawUsageChart();
        }
        catch (Exception ex)
        {
            ManagementStatusText.Text = "Could not refresh reports: " + ex.Message;
        }
    }

    private void ReportFilters_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializingReportFilters) return;
        if (ReferenceEquals(sender, ReportDeviceFilterCombo) || ReferenceEquals(sender, ReportFromDatePicker) || ReferenceEquals(sender, ReportToDatePicker))
            ReloadDateSensitiveReportData();
        ApplyReportFilters();
    }

    private void ReloadDateSensitiveReportData()
    {
        if (!_databaseReady || ReportDeviceFilterCombo is null) return;
        var from = ReportFromDatePicker?.SelectedDate?.Date;
        var to = ReportToDatePicker?.SelectedDate?.Date;
        if (from.HasValue && to.HasValue && from.Value > to.Value) return;
        var mac = GetReportDeviceFilterMac();
        _allUsageByDeviceReportRows = _database.GetUsageByDevice(30, mac, from, to);
        _hourlyUsageReportRows = _database.GetHourlyUsage(24, mac, from, to);
    }

    private void ClearReportFilters_Click(object sender, RoutedEventArgs e)
    {
        _initializingReportFilters = true;
        try
        {
            ReportSearchBox.Clear();
            ReportFromDatePicker.SelectedDate = null;
            ReportToDatePicker.SelectedDate = null;
            if (ReportDeviceFilterCombo.Items.Count > 0) ReportDeviceFilterCombo.SelectedIndex = 0;
            PopulateReportValueFilter(selectAll: true);
        }
        finally { _initializingReportFilters = false; }
        ReloadDateSensitiveReportData();
        ApplyReportFilters();
    }

    private string GetReportDeviceFilterMac() => (ReportDeviceFilterCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
    private string GetReportValueFilter() => (ReportValueFilterCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
    private string GetReportSearchText() => ReportSearchBox?.Text?.Trim() ?? "";

    private void PopulateReportDeviceFilter()
    {
        if (ReportDeviceFilterCombo is null) return;
        var selectedMac = GetReportDeviceFilterMac();
        _initializingReportFilters = true;
        try
        {
            ReportDeviceFilterCombo.Items.Clear();
            ReportDeviceFilterCombo.Items.Add(new ComboBoxItem { Content = "All devices", Tag = "" });
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in _database.GetDevices())
            {
                if (string.IsNullOrWhiteSpace(d.MacAddress)) continue;
                var reportDeviceName = !string.IsNullOrWhiteSpace(d.UserAlias)
                    ? d.UserAlias
                    : !string.IsNullOrWhiteSpace(d.DetectedName)
                        ? d.DetectedName
                        : d.MacAddress;
                map[d.MacAddress] = reportDeviceName;
            }
            foreach (var r in _allSessionReportRows) if (!string.IsNullOrWhiteSpace(r.MacAddress)) map[r.MacAddress] = PreferReportName(map, r.MacAddress, r.DeviceName);
            foreach (var r in _allEventReportRows) if (!string.IsNullOrWhiteSpace(r.MacAddress)) map[r.MacAddress] = PreferReportName(map, r.MacAddress, r.DeviceName);
            foreach (var r in _allSiteVisitReportRows) if (!string.IsNullOrWhiteSpace(r.MacAddress)) map[r.MacAddress] = PreferReportName(map, r.MacAddress, r.DeviceName);
            foreach (var r in _allQuotaAlertReportRows) if (!string.IsNullOrWhiteSpace(r.MacAddress)) map[r.MacAddress] = PreferReportName(map, r.MacAddress, r.DeviceName);
            foreach (var item in map.OrderBy(kv => kv.Value, StringComparer.OrdinalIgnoreCase))
                ReportDeviceFilterCombo.Items.Add(new ComboBoxItem { Content = $"{item.Value} ({item.Key})", Tag = item.Key });
            ReportDeviceFilterCombo.SelectedIndex = 0;
            if (!string.IsNullOrWhiteSpace(selectedMac))
                for (int i = 1; i < ReportDeviceFilterCombo.Items.Count; i++)
                    if (string.Equals((ReportDeviceFilterCombo.Items[i] as ComboBoxItem)?.Tag?.ToString(), selectedMac, StringComparison.OrdinalIgnoreCase)) { ReportDeviceFilterCombo.SelectedIndex = i; break; }
        }
        finally { _initializingReportFilters = false; }
    }

    private static string PreferReportName(Dictionary<string, string> map, string mac, string proposed)
    {
        if (!map.TryGetValue(mac, out var prior) || string.IsNullOrWhiteSpace(prior) || prior.Equals(mac, StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrWhiteSpace(proposed) ? mac : proposed;
        return prior;
    }

    private void PopulateReportValueFilter(bool selectAll = false)
    {
        if (ReportValueFilterCombo is null || ReportsTabs is null) return;
        var selectedValue = GetReportValueFilter();
        var values = ReportsTabs.SelectedIndex switch
        {
            0 => _allSessionReportRows.Select(r => r.Result),
            1 => _allEventReportRows.Select(r => r.EventType),
            2 => _allSiteVisitReportRows.Select(r => r.DetectionMethod),
            3 => _allQuotaAlertReportRows.SelectMany(r => new[] { r.Period, r.Level }),
            _ => Enumerable.Empty<string>()
        };
        _initializingReportFilters = true;
        try
        {
            ReportValueFilterCombo.Items.Clear();
            ReportValueFilterCombo.Items.Add(new ComboBoxItem { Content = "All values", Tag = "" });
            foreach (var value in values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v, StringComparer.OrdinalIgnoreCase))
                ReportValueFilterCombo.Items.Add(new ComboBoxItem { Content = value, Tag = value });
            ReportValueFilterLabel.Text = ReportsTabs.SelectedIndex switch { 0 => "Session result", 1 => "Event type", 2 => "Detection method", 3 => "Cycle / alert level", _ => "Type / level" };
            ReportValueFilterCombo.SelectedIndex = 0;
            if (!selectAll && !string.IsNullOrWhiteSpace(selectedValue))
                for (int i = 1; i < ReportValueFilterCombo.Items.Count; i++)
                    if (string.Equals((ReportValueFilterCombo.Items[i] as ComboBoxItem)?.Tag?.ToString(), selectedValue, StringComparison.OrdinalIgnoreCase)) { ReportValueFilterCombo.SelectedIndex = i; break; }
        }
        finally { _initializingReportFilters = false; }
    }

    private void ApplyReportFilters()
    {
        if (SessionsReportGrid is null || ReportSearchBox is null || ReportDeviceFilterCombo is null || ReportValueFilterCombo is null) return;
        var search = GetReportSearchText();
        var mac = GetReportDeviceFilterMac();
        var valueFilter = GetReportValueFilter();
        var from = ReportFromDatePicker?.SelectedDate?.Date;
        var to = ReportToDatePicker?.SelectedDate?.Date;
        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            ReportFilterStatusText.Text = "From date must be on or before To date.";
            ReportFilterStatusText.Visibility = Visibility.Visible;
            return;
        }
        ReportFilterStatusText.Visibility = Visibility.Collapsed;
        ReportFilterStatusText.Text = "";

        _filteredSessionReportRows = _allSessionReportRows.Where(r => DeviceMatch(r.MacAddress, mac) && DateMatch(r.Started, from, to) && SearchMatch(search, r.DeviceName, r.IpAddress, r.MacAddress, r.Started, r.Ended, r.Duration, r.Download, r.Upload, r.Total, r.Result) && (ReportsTabs.SelectedIndex != 0 || ValueMatch(0, valueFilter, r.Result))).ToList();
        _filteredEventReportRows = _allEventReportRows.Where(r => DeviceMatch(r.MacAddress, mac) && DateMatch(r.Timestamp, from, to) && SearchMatch(search, r.Timestamp, r.DeviceName, r.MacAddress, r.EventType, r.Details) && (ReportsTabs.SelectedIndex != 1 || ValueMatch(1, valueFilter, r.EventType))).ToList();
        _filteredSiteVisitReportRows = _allSiteVisitReportRows.Where(r => DeviceMatch(r.MacAddress, mac) && DateMatch(r.Timestamp, from, to) && SearchMatch(search, r.Timestamp, r.DeviceName, r.MacAddress, r.Domain, r.DetectionMethod) && (ReportsTabs.SelectedIndex != 2 || ValueMatch(2, valueFilter, r.DetectionMethod))).ToList();
        _filteredQuotaAlertReportRows = _allQuotaAlertReportRows.Where(r => DeviceMatch(r.MacAddress, mac) && DateMatch(r.Timestamp, from, to) && SearchMatch(search, r.Timestamp, r.DeviceName, r.MacAddress, r.Period, r.Level, r.Used, r.Limit, r.Message) && (ReportsTabs.SelectedIndex != 3 || ValueMatch(3, valueFilter, r.Period, r.Level))).ToList();
        _filteredUsageByDeviceReportRows = _allUsageByDeviceReportRows.Where(r => DeviceMatch(r.MacAddress, mac) && SearchMatch(search, r.DeviceName, r.MacAddress, r.Download, r.Upload, r.Total)).ToList();
        _filteredHourlyUsageReportRows = _hourlyUsageReportRows.Where(r => (!from.HasValue || r.HourLocal.Date >= from.Value) && (!to.HasValue || r.HourLocal.Date <= to.Value)).ToList();

        SessionsReportGrid.ItemsSource = _filteredSessionReportRows;
        EventsReportGrid.ItemsSource = _filteredEventReportRows;
        SiteVisitsReportGrid.ItemsSource = _filteredSiteVisitReportRows;
        QuotaAlertsReportGrid.ItemsSource = _filteredQuotaAlertReportRows;
        UsageByDeviceReportGrid.ItemsSource = _filteredUsageByDeviceReportRows;
        TopDomainsReportGrid.ItemsSource = BuildTopDomainsFromFilteredVisits(_filteredSiteVisitReportRows);
        DrawUsageChart();
    }

    private static List<TopDomainReportRow> BuildTopDomainsFromFilteredVisits(IEnumerable<SiteVisitReportRow> visits)
    {
        return visits
            .Where(v => !string.IsNullOrWhiteSpace(v.Domain))
            .GroupBy(v => v.Domain.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new TopDomainReportRow
            {
                Domain = g.OrderBy(v => v.Domain, StringComparer.OrdinalIgnoreCase).First().Domain,
                QueryCount = g.Count(),
                DeviceCount = g.Select(v => v.MacAddress).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                LastSeen = g.OrderByDescending(v => v.Timestamp, StringComparer.Ordinal).First().Timestamp
            })
            .OrderByDescending(r => r.QueryCount)
            .ThenBy(r => r.Domain, StringComparer.OrdinalIgnoreCase)
            .Take(20)
            .ToList();
    }

    private static bool DeviceMatch(string rowMac, string selectedMac) => string.IsNullOrWhiteSpace(selectedMac) || rowMac.Equals(selectedMac, StringComparison.OrdinalIgnoreCase);
    private static bool SearchMatch(string search, params string[] fields) => string.IsNullOrWhiteSpace(search) || fields.Any(f => (f ?? "").Contains(search, StringComparison.OrdinalIgnoreCase));
    private static bool ValueMatch(int reportIndex, string selected, params string[] values)
    {
        if (string.IsNullOrWhiteSpace(selected)) return true;
        if (reportIndex is 0 or 1 or 2) return values.Any(v => v.Equals(selected, StringComparison.OrdinalIgnoreCase));
        if (reportIndex == 3) return values.Any(v => v.Equals(selected, StringComparison.OrdinalIgnoreCase));
        return true;
    }
    private static bool DateMatch(string timestamp, DateTime? from, DateTime? to)
    {
        if (!from.HasValue && !to.HasValue) return true;
        if (!DateTime.TryParse(timestamp, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var parsed)) return false;
        var date = parsed.Date;
        return (!from.HasValue || date >= from.Value) && (!to.HasValue || date <= to.Value);
    }

    private void UsageChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawUsageChart();

    private void DrawUsageChart()
    {
        if (UsageChartCanvas is null || UsageChartEmptyText is null) return;
        UsageChartCanvas.Children.Clear();
        var rows = _filteredHourlyUsageReportRows;
        var width = UsageChartCanvas.ActualWidth;
        var height = UsageChartCanvas.ActualHeight;
        if (width < 100 || height < 80) return;
        var maxTotal = rows.Count == 0 ? 0 : rows.Max(r => r.TotalBytes);
        if (maxTotal <= 0)
        {
            UsageChartEmptyText.Visibility = Visibility.Visible;
            return;
        }
        UsageChartEmptyText.Visibility = Visibility.Collapsed;
        const double left = 46, right = 10, top = 12, bottom = 32;
        var plotWidth = Math.Max(20, width - left - right);
        var plotHeight = Math.Max(20, height - top - bottom);

        for (var i = 0; i <= 4; i++)
        {
            var y = top + plotHeight * i / 4d;
            var line = new System.Windows.Shapes.Line
            {
                X1 = left, X2 = width - right, Y1 = y, Y2 = y,
                Stroke = new SolidColorBrush(Color.FromRgb(55, 65, 81)), StrokeThickness = 1
            };
            UsageChartCanvas.Children.Add(line);
            var amount = maxTotal * (4 - i) / 4d;
            var label = new TextBlock { Text = FormatUsage((long)amount), FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175)) };
            Canvas.SetLeft(label, 0); Canvas.SetTop(label, Math.Max(0, y - 7)); UsageChartCanvas.Children.Add(label);
        }

        var count = Math.Max(1, rows.Count);
        var step = plotWidth / count;
        var barWidth = Math.Max(2, Math.Min(18, step * 0.62));
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var x = left + i * step + (step - barWidth) / 2;
            var downloadH = plotHeight * row.DownloadBytes / maxTotal;
            var uploadH = plotHeight * row.UploadBytes / maxTotal;
            if (downloadH > 0)
            {
                var downBar = new System.Windows.Shapes.Rectangle { Width = barWidth, Height = downloadH, Fill = new SolidColorBrush(Color.FromRgb(59, 130, 246)), ToolTip = $"{row.HourLabel} download: {FormatUsage(row.DownloadBytes)}" };
                Canvas.SetLeft(downBar, x); Canvas.SetTop(downBar, top + plotHeight - downloadH); UsageChartCanvas.Children.Add(downBar);
            }
            if (uploadH > 0)
            {
                var upBar = new System.Windows.Shapes.Rectangle { Width = barWidth, Height = uploadH, Fill = new SolidColorBrush(Color.FromRgb(52, 211, 153)), ToolTip = $"{row.HourLabel} upload: {FormatUsage(row.UploadBytes)}" };
                Canvas.SetLeft(upBar, x); Canvas.SetTop(upBar, top + plotHeight - downloadH - uploadH); UsageChartCanvas.Children.Add(upBar);
            }
            if (i % 3 == 0 || i == rows.Count - 1)
            {
                var label = new TextBlock { Text = row.HourLabel, FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175)) };
                Canvas.SetLeft(label, Math.Max(left, x - 4)); Canvas.SetTop(label, top + plotHeight + 5); UsageChartCanvas.Children.Add(label);
            }
        }

        var legendDownload = new System.Windows.Shapes.Rectangle { Width = 9, Height = 9, Fill = new SolidColorBrush(Color.FromRgb(59, 130, 246)) };
        Canvas.SetLeft(legendDownload, Math.Max(left, width - 145)); Canvas.SetTop(legendDownload, 0); UsageChartCanvas.Children.Add(legendDownload);
        var downText = new TextBlock { Text = "Download", FontSize = 10, Foreground = Brushes.LightGray };
        Canvas.SetLeft(downText, Math.Max(left + 12, width - 132)); Canvas.SetTop(downText, -2); UsageChartCanvas.Children.Add(downText);
        var legendUpload = new System.Windows.Shapes.Rectangle { Width = 9, Height = 9, Fill = new SolidColorBrush(Color.FromRgb(52, 211, 153)) };
        Canvas.SetLeft(legendUpload, Math.Max(left + 80, width - 65)); Canvas.SetTop(legendUpload, 0); UsageChartCanvas.Children.Add(legendUpload);
        var upText = new TextBlock { Text = "Upload", FontSize = 10, Foreground = Brushes.LightGray };
        Canvas.SetLeft(upText, Math.Max(left + 92, width - 52)); Canvas.SetTop(upText, -2); UsageChartCanvas.Children.Add(upText);
    }

    private void ExportReportsCsv_Click(object sender, RoutedEventArgs e)
    {
        if (!_databaseReady) return;
        var choice = (ReportExportTypeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Connection sessions";
        var dialog = new SaveFileDialog
        {
            Title = "Export Hotspot Manager report",
            Filter = "CSV files (*.csv)|*.csv",
            AddExtension = true,
            DefaultExt = ".csv",
            FileName = "HotspotManager-" + MakeSafeFileName(choice) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv"
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            var lines = new List<string>();
            switch (choice)
            {
                case "Event log":
                    lines.Add(CsvLine("Time", "Device", "MAC", "Event", "Details"));
                    lines.AddRange(_filteredEventReportRows.Select(r => CsvLine(r.Timestamp, r.DeviceName, r.MacAddress, r.EventType, r.Details)));
                    break;
                case "Site visits (DNS)":
                    lines.Add(CsvLine("Time", "Device", "MAC", "Domain", "Detection method"));
                    lines.AddRange(_filteredSiteVisitReportRows.Select(r => CsvLine(r.Timestamp, r.DeviceName, r.MacAddress, r.Domain, r.DetectionMethod)));
                    break;
                case "Quota alerts":
                    lines.Add(CsvLine("Time", "Device", "MAC", "Cycle", "Level", "Used", "Limit", "Message"));
                    lines.AddRange(_filteredQuotaAlertReportRows.Select(r => CsvLine(r.Timestamp, r.DeviceName, r.MacAddress, r.Period, r.Level, r.Used, r.Limit, r.Message)));
                    break;
                case "Usage by device":
                    lines.Add(CsvLine("Device", "MAC", "Download", "Upload", "Total", "Total bytes"));
                    lines.AddRange(_filteredUsageByDeviceReportRows.Select(r => CsvLine(r.DeviceName, r.MacAddress, r.Download, r.Upload, r.Total, r.TotalBytes.ToString(System.Globalization.CultureInfo.InvariantCulture))));
                    break;
                case "Hourly usage":
                    lines.Add(CsvLine("Hour", "Download bytes", "Upload bytes", "Total bytes"));
                    lines.AddRange(_filteredHourlyUsageReportRows.Select(r => CsvLine(r.HourLocal.ToString("yyyy-MM-dd HH:mm"), r.DownloadBytes.ToString(System.Globalization.CultureInfo.InvariantCulture), r.UploadBytes.ToString(System.Globalization.CultureInfo.InvariantCulture), r.TotalBytes.ToString(System.Globalization.CultureInfo.InvariantCulture))));
                    break;
                case "Most visited domains":
                    lines.Add(CsvLine("Domain", "DNS query count", "Distinct devices", "Last seen"));
                    lines.AddRange(BuildTopDomainsFromFilteredVisits(_filteredSiteVisitReportRows).Select(r => CsvLine(r.Domain, r.QueryCount.ToString(System.Globalization.CultureInfo.InvariantCulture), r.DeviceCount.ToString(System.Globalization.CultureInfo.InvariantCulture), r.LastSeen)));
                    break;
                default:
                    lines.Add(CsvLine("Device", "IP address", "MAC", "Started", "Ended", "Duration", "Download", "Upload", "Total", "Result"));
                    lines.AddRange(_filteredSessionReportRows.Select(r => CsvLine(r.DeviceName, r.IpAddress, r.MacAddress, r.Started, r.Ended, r.Duration, r.Download, r.Upload, r.Total, r.Result)));
                    break;
            }
            File.WriteAllLines(dialog.FileName, lines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            ThemedMessageDialog.Show($"Report exported successfully.\n\n{dialog.FileName}", "Export complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            ThemedMessageDialog.Show("Could not export the report.\n\n" + ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string CsvLine(params string[] values) => string.Join(",", values.Select(CsvEscape));
    private static string CsvEscape(string? value)
    {
        value ??= "";
        return "\"" + value.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
    }
    private static string MakeSafeFileName(string value) => string.Concat(value.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '-')).Trim('-');

    private void ShowQuotaNotification(string title, string message)
    {
        try
        {
            var toast = new Window
            {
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
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(17, 24, 39)),
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 158, 11)),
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
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(253, 230, 138)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(header, 0);
            Grid.SetColumn(header, 0);
            layout.Children.Add(header);
            var close = new Button
            {
                Content = "×", Width = 24, Height = 24, Padding = new Thickness(0),
                Background = System.Windows.Media.Brushes.Transparent, Foreground = System.Windows.Media.Brushes.White,
                BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand
            };
            Grid.SetRow(close, 0); Grid.SetColumn(close, 1);
            layout.Children.Add(close);
            var body = new TextBlock
            {
                Text = message,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(229, 231, 235)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            Grid.SetRow(body, 1); Grid.SetColumnSpan(body, 2);
            layout.Children.Add(body);
            border.Child = layout;
            toast.Content = border;
            close.Click += (_, _) => toast.Close();

            _activeQuotaToasts.Add(toast);
            PositionQuotaToasts();
            toast.Closed += (_, _) =>
            {
                _activeQuotaToasts.Remove(toast);
                PositionQuotaToasts();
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
            ManagementStatusText.Text = title + ": " + message;
            ManagementStatusText.Foreground = System.Windows.Media.Brushes.Gold;
        }
    }

    private void PositionQuotaToasts()
    {
        var workArea = SystemParameters.WorkArea;
        for (var i = 0; i < _activeQuotaToasts.Count; i++)
        {
            var toast = _activeQuotaToasts[i];
            toast.Left = workArea.Right - toast.Width - 16;
            toast.Top = workArea.Bottom - toast.Height - 16 - (i * (toast.Height + 8));
        }
    }

    private void QuotaTimer_Tick(object? sender, EventArgs e)
    {
        EnsureCurrentMonthUsage(saveWhenChanged: true);
        EnsureDeviceQuotaPeriods(saveWhenChanged: true);
        UpdateMonthlyUsageFooter();
        CheckDeviceQuotaWarnings();
        if (MainTabControl.SelectedIndex == 3 && DateTime.UtcNow - _lastReportsRefreshUtc >= TimeSpan.FromSeconds(10))
            RefreshReportsData();
        if (_databaseReady && DateTime.UtcNow - _lastWebsiteBlockRefreshUtc >= TimeSpan.FromMinutes(5))
            _ = RefreshWebsiteBlockRulesAsync();
        try
        {
            if (_trafficMonitor?.IsRunning != true)
            {
                var stoppedStatus = _trafficMonitor?.Status ?? "Packet meter: OFF";
                TrafficEngineStatusText.Text = stoppedStatus;
                TrafficEngineStatusText.Foreground = _trafficMonitor?.FailureMessage is null
                    ? System.Windows.Media.Brushes.Gray
                    : System.Windows.Media.Brushes.IndianRed;
                foreach (var row in _devices)
                {
                    row.CanControlInternet = false;
                    row.SpeedText = "—";
                }
                DevicesGrid.Items.Refresh();
                UpdateDeviceRowsFromEngine();
                return;
            }
            CollectTrafficSamples();
            CheckDeviceQuotaWarnings();
            UpdateDeviceRowsFromEngine();
            SyncMonitorClientsAndPolicies();
            if (_trafficMonitor != null)
            {
                TrafficEngineStatusText.Text = _trafficMonitor.Status;
                TrafficEngineStatusText.Foreground = _trafficMonitor.EnforcementError is null
                    ? System.Windows.Media.Brushes.LightGreen
                    : System.Windows.Media.Brushes.IndianRed;
                TrafficEngineStatusText.ToolTip = $"Frames observed on hotspot adapter: {_trafficMonitor.PacketsSeen:N0}; frames matched to clients: {_trafficMonitor.ClientPacketsSeen:N0}; download: {FormatUsage(_trafficMonitor.DownloadBytes)}; upload: {FormatUsage(_trafficMonitor.UploadBytes)}; clients currently blocked by WFP: {_trafficMonitor.BlockedClientCount}.";
            }
            UpdateQuotaStatus(_quotaStopRequested
                ? (_trafficMonitor?.EnforcementError is null ? "Total quota reached; WFP block requests applied. Verify clients have lost Internet access." : "Total quota reached; WFP filter error requires attention.")
                : null);
        }
        catch (Exception ex)
        {
            TrafficEngineStatusText.Text = $"Packet meter error: {ex.Message}";
            TrafficEngineStatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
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
        var now = DateTime.UtcNow;
        var elapsed = Math.Max(0.1, (now - _lastMeterSampleUtc).TotalSeconds);
        _lastMeterSampleUtc = now;
        long receivedAndSent = 0;
        var sampleNow = DateTime.Now;
        foreach (var sample in monitor.DrainSamples(elapsed))
        {
            _trafficEngine.ProcessSample(sample);
            var downDelta = Math.Max(0, sample.BytesReceived);
            var upDelta = Math.Max(0, sample.BytesSent);
            if (_databaseReady && (downDelta > 0 || upDelta > 0))
            {
                _database.AddSessionTraffic(sample.DeviceKey, downDelta, upDelta);
                var prior = _reportUsageBuffer.GetValueOrDefault(sample.DeviceKey);
                _reportUsageBuffer[sample.DeviceKey] = (SaturatingAdd(prior.Download, downDelta), SaturatingAdd(prior.Upload, upDelta));
            }
            EnsureDeviceQuotaPeriodForMac(sample.DeviceKey, sampleNow);
            var deviceDelta = SaturatingAdd(Math.Max(0, sample.BytesReceived), Math.Max(0, sample.BytesSent));
            var newCycleUsed = SaturatingAdd(_quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(sample.DeviceKey), deviceDelta);
            _quotaState.DeviceQuotaPeriodUsedBytes[sample.DeviceKey] = newCycleUsed;
            _trafficEngine.SetDeviceQuotaUsedBytes(sample.DeviceKey, newCycleUsed);
            receivedAndSent = SaturatingAdd(receivedAndSent, sample.BytesReceived);
            receivedAndSent = SaturatingAdd(receivedAndSent, sample.BytesSent);
        }
        if (DateTime.UtcNow - _lastReportUsageFlushUtc >= TimeSpan.FromSeconds(10)) FlushReportUsageBuffer();
        _quotaState.TotalUsedBytes = _trafficEngine.SessionTotalBytes;
        EnsureCurrentMonthUsage();
        _quotaState.MonthlyUsedBytes = SaturatingAdd(_quotaState.MonthlyUsedBytes, receivedAndSent);
        SaveQuotaState();
        UpdateMonthlyUsageFooter();
    }

    private void UpdateDeviceRowsFromEngine()
    {
        var meterOn = _trafficMonitor?.IsRunning == true;
        foreach (var row in _devices.Concat(_allDevices))
        {
            var snapshot = _trafficEngine.GetDevice(row.MacAddress);
            if (snapshot == null) continue;
            row.UsageText = meterOn ? FormatUsage(snapshot.SessionTotalBytes) : (row.IsOnline ? row.UsageText : "—");
            row.TotalUsageText = FormatUsage(snapshot.LifetimeTotalBytes);
            row.DownloadTotalText = FormatUsage(snapshot.LifetimeReceivedBytes);
            row.UploadTotalText = FormatUsage(snapshot.LifetimeSentBytes);
            row.SpeedText = meterOn && row.IsOnline ? FormatSpeed(snapshot.DownloadKbps, snapshot.UploadKbps) : "—";
            if (meterOn && row.IsOnline)
            {
                row.SpeedHistory.Add(snapshot.DownloadKbps + snapshot.UploadKbps);
                while (row.SpeedHistory.Count > 30) row.SpeedHistory.RemoveAt(0);
            }
            row.QuotaText = _devices.Contains(row) ? FormatQuota(snapshot) : FormatQuotaForDevice(snapshot, row.MacAddress);
            row.DownloadLimitMbps = snapshot.DownloadLimitMbps;
            row.UploadLimitMbps = snapshot.UploadLimitMbps;
            row.QuotaExceeded = snapshot.QuotaExceeded;
            row.InternetEnabled = snapshot.InternetEnabled && !snapshot.QuotaExceeded;
            row.CanControlInternet = meterOn;
        }
        DevicesGrid.Items.Refresh();
        AllDevicesGrid.Items.Refresh();
        _allDevicesView?.Refresh();
        UpdateManagementSummary();
    }

    private void TrafficMonitor_SiteVisitDetected(object? sender, SiteVisitDetectedEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!_databaseReady) return;
            try
            {
                _database.RecordSiteVisit(e.MacAddress, e.Domain, e.TimestampUtc);
                if (MainTabControl.SelectedIndex == 3) RefreshReportsData();
            }
            catch (Exception ex) { ManagementStatusText.Text = "Could not record DNS domain: " + ex.Message; }
        }));
    }

    private void FlushReportUsageBuffer()
    {
        if (!_databaseReady || _reportUsageBuffer.Count == 0) { _lastReportUsageFlushUtc = DateTime.UtcNow; return; }
        var now = DateTime.UtcNow;
        foreach (var item in _reportUsageBuffer.ToArray())
        {
            if (item.Value.Download > 0 || item.Value.Upload > 0)
                _database.RecordUsageSample(item.Key, item.Value.Download, item.Value.Upload, now);
        }
        _reportUsageBuffer.Clear();
        _lastReportUsageFlushUtc = now;
    }

    private void TrafficMonitor_DeviceQuotaReached(object? sender, DeviceQuotaExceededEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            foreach (var row in _devices.Concat(_allDevices).Where(d => d.MacAddress.Equals(e.MacAddress, StringComparison.OrdinalIgnoreCase)))
            {
                row.InternetEnabled = false;
                row.QuotaExceeded = true;
            }
            QuotaStatusText.Text = _trafficMonitor?.EnforcementError is null
                ? $"Device quota reached: {e.MacAddress}. WFP accepted a block request; verify Internet access is stopped."
                : $"Device quota reached: {e.MacAddress}, but the block filter failed: {_trafficMonitor.EnforcementError}";
            if (_databaseReady)
            {
                var used = _quotaState.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(e.MacAddress);
                var limit = _quotaState.DeviceQuotas.TryGetValue(e.MacAddress, out var q) ? (long)QuotaToBytes(q, _quotaState.DeviceQuotaUnits.GetValueOrDefault(e.MacAddress, "MB")) : 0;
                var period = GetDeviceQuotaPeriod(e.MacAddress);
                _database.RecordQuotaAlert(e.MacAddress, period, 100, used, limit, QuotaStatusText.Text);
                _database.RecordEvent(e.MacAddress, "QUOTA_EXCEEDED", QuotaStatusText.Text);
            }
            DevicesGrid.Items.Refresh();
            AllDevicesGrid.Items.Refresh();
            _allDevicesView?.Refresh();
        }));
    }

    private void TrafficMonitor_TotalQuotaReached(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_quotaStopRequested) return;
            _quotaStopRequested = true;
            if (_databaseReady)
            {
                var limit = (long)QuotaToBytes(_quotaState.TotalQuotaGb, "GB");
                var used = _trafficMonitor?.SessionTotalBytes ?? _trafficEngine.SessionTotalBytes;
                var message = $"Global output quota reached at {FormatUsage(used)} of {FormatUsage(limit)}. The active sharing route will be stopped.";
                _database.RecordQuotaAlert(null, "Global", 100, used, limit, message);
                _database.RecordEvent(null, "GLOBAL_QUOTA_EXCEEDED", message);
            }
            // Stop the active output for the selected routing mode. Per-device quotas/manual
            // toggles use WFP filters and leave the client association intact.
            if (_ethernetSharingActive)
                _ = StopEthernetSharingInternalAsync("Global quota reached — Ethernet sharing stopped automatically.");
            else
                _ = StopHotspotInternalAsync("Total hotspot quota reached — hotspot stopped automatically.");
        }));
    }

    private void UpdateQuotaStatus(string? prefix = null)
    {
        var usedBytes = _trafficEngine.SessionTotalBytes;
        var limitBytes = (long)QuotaToBytes(_quotaState.TotalQuotaGb, "GB");
        var outputLabel = _ethernetSharingActive ? "Ethernet sharing session" : "hotspot session";
        var text = $"{FormatUsage(usedBytes)} / {FormatUsage(limitBytes)} used this {outputLabel}";
        if (!string.IsNullOrWhiteSpace(prefix)) text = prefix + "  •  " + text;
        QuotaStatusText.Text = text;
        UpdateMonthlyUsageFooter();
    }

    private static string FormatQuota(DeviceTrafficSnapshot snapshot) =>
        !snapshot.QuotaEnabled || snapshot.QuotaBytes <= 0 ? "Not set" : FormatUsage(snapshot.QuotaBytes);

    private string FormatQuotaForDevice(DeviceTrafficSnapshot snapshot, string mac) =>
        !snapshot.QuotaEnabled || snapshot.QuotaBytes <= 0
            ? "Not set"
            : $"{FormatUsage(snapshot.QuotaBytes)} / {GetDeviceQuotaPeriod(mac)}";

    private static string FormatUsage(long bytes)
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
        _quotaTimer.Stop();
        _deviceRefreshTimer.Stop();
        try { _trafficMonitor?.Stop(); } catch { }
        try { CollectTrafficSamples(); } catch { }
        try { FlushReportUsageBuffer(); } catch { }
        try
        {
            if (_databaseReady)
            {
                foreach (var mac in _previousOnlineMacs.ToArray())
                {
                    _database.EndDeviceSession(mac, "Application closed");
                    _database.RecordEvent(mac, "DEVICE_DISCONNECTED", "Traffic monitoring ended because Hotspot Manager was closed.");
                }
                _database.CloseAllOpenSessions("Application closed");
                _database.RecordEvent(null, "APPLICATION_CLOSED", "Hotspot Manager closed.");
            }
        }
        catch { }
        _trafficMonitor?.Dispose();
        _trafficMonitor = null;
        base.OnClosed(e);
    }
}
