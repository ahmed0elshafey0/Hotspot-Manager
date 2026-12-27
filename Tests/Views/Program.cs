using HotspotManager.Engine;
using HotspotManager.Models;
using System.Collections.ObjectModel;
using System.Windows.Data;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HotspotManager;

internal static class ViewChecks
{
    private static readonly string[] TableNames = ["HomeConnectedDevicesGrid", "DevicesGrid", "AllDevicesGrid",
        "SessionsReportGrid", "EventsReportGrid", "SiteVisitsReportGrid", "QuotaAlertsReportGrid",
        "UsageByDeviceReportGrid", "TopDomainsReportGrid", "WebsiteBlockRulesGrid"];

    private static T FindVisual<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) return match;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = FindVisual<T>(VisualTreeHelper.GetChild(root, i));
            if (child != null) return child;
        }
        return null;
    }

    private static void CheckTables(MainWindow window)
    {
        var names = TableNames;
        int count = 0;
        foreach (var name in names)
        {
            var table = (DataGrid)window.FindName(name);
            if (table.HorizontalScrollBarVisibility != ScrollBarVisibility.Auto || table.Columns.Any(column => !column.Width.IsStar))
                throw new InvalidOperationException(name + " initial width/scroll behavior");
            var header = new System.Windows.Controls.Primitives.DataGridColumnHeader { Style = table.ColumnHeaderStyle };
            if (header.HorizontalContentAlignment != HorizontalAlignment.Center ||
                header.VerticalContentAlignment != VerticalAlignment.Center)
                throw new InvalidOperationException(name + " header alignment");
            foreach (var column in table.Columns.OfType<DataGridTextColumn>())
            {
                var text = new TextBlock { Style = column.ElementStyle };
                if (text.TextAlignment != TextAlignment.Center || text.VerticalAlignment != VerticalAlignment.Center)
                    throw new InvalidOperationException(name + " alignment: " + column.Header);
                count++;
            }
            foreach (var column in table.Columns.OfType<DataGridTemplateColumn>())
            {
                var root = (FrameworkElement)column.CellTemplate.LoadContent();
                var centered = root is TextBlock label ? label.TextAlignment == TextAlignment.Center :
                    root.HorizontalAlignment == HorizontalAlignment.Center;
                if (!centered || root.VerticalAlignment != VerticalAlignment.Center)
                    throw new InvalidOperationException(name + " template alignment: " + column.Header);
                count++;
            }
        }
        Console.WriteLine($"Alignment passed for {count} columns in {names.Length} tables");
    }

    private static void CheckVisibleTableWidths(MainWindow window)
    {
        foreach (var name in TableNames)
        {
            var table = (DataGrid)window.FindName(name);
            if (!table.IsVisible || table.ActualWidth < 1) continue;
            var view = FindVisual<ScrollViewer>(table);
            if (view != null && view.ScrollableWidth > 2)
                throw new InvalidOperationException($"{name}: horizontal overflow at default widths ({view.ScrollableWidth})");
        }
    }

    [STAThread]
    public static void Main()
    {
        // The real window initializes per-user storage. Only run on the disposable CI desktop.
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") throw new InvalidOperationException("CI only");
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var assembly = typeof(MainWindow).Assembly;
        var theme = assembly.GetType("HotspotManager.Services.ThemeService", true);
        theme.GetMethod("Initialize").Invoke(null, null);
        var window = new MainWindow();
        var nav = (ListBox)window.FindName("MainTabControl");
        var pages = new[] { "Home", "Hotspot", "Devices", "Reports", "WebsiteBlocking", "About" };
        if (window.WindowState != WindowState.Maximized || window.FindName("ThemeButton") != null)
            throw new InvalidOperationException("Expected maximized light-only startup");
        string[] allowed = ["#FFE5EEE4", "#FFF6F4E8", "#FFC0E1D2", "#FFDC9B9B",
            "#FF2E4F4F", "#FF2C3333", "#FF0E8388", "#FFAE445A", "#FFFFFFFF", "#FF000000"];
        foreach (var key in app.Resources.Keys.OfType<string>().Where(k => k.EndsWith("Brush")))
        {
            var hex = ((SolidColorBrush)app.Resources[key]).Color.ToString();
            if (!allowed.Contains(hex)) throw new InvalidOperationException($"Unexpected light brush {key} {hex}");
        }
        window.Show();
        if (!window.Title.Contains(assembly.GetName().Version.ToString(3)) || window.FindName("ExitButton") is not Button)
            throw new InvalidOperationException("Expected a visible version and Exit button");
        var outputMode = (ComboBox)window.FindName("OutputModeCombo");
        var initialMode = outputMode.SelectedIndex;
        var overview = (Border)window.FindName("RoutingOverviewCard");
        var dnsCard = (Border)window.FindName("RoutingDnsCard");
        var quotaCard = (Border)window.FindName("HotspotQuotaCard");
        if (overview.Parent != quotaCard.Parent || dnsCard.Parent == overview.Parent ||
            ((StackPanel)overview.Parent).Children[0] != overview ||
            ((StackPanel)dnsCard.Parent).Children[2] != dnsCard)
            throw new InvalidOperationException("Unexpected routing card positions");
        foreach (int mode in new[] { 0, 1, 2, 0 })
        {
            outputMode.SelectedIndex = mode;
            if (quotaCard.Visibility != (mode == 0 ? Visibility.Visible : Visibility.Collapsed))
                throw new InvalidOperationException("Quota card must follow Wi-Fi output only");
        }
        outputMode.SelectedIndex = 2;
        if ((outputMode.SelectedItem as ComboBoxItem)?.Content?.ToString() != "Static Gateway (NAT)" ||
            ((FrameworkElement)window.FindName("EthernetSharingControlsPanel")).Visibility != Visibility.Visible)
            throw new InvalidOperationException("Static gateway must expose wired sharing controls");
        outputMode.SelectedIndex = initialMode;
        var targets = (ComboBox)window.FindName("TargetAdapterSelector");
        var choices = (ObservableCollection<AdapterRow>)targets.ItemsSource;
        var originalTarget = targets.SelectedItem;
        var lan = new AdapterRow { Id = Guid.NewGuid().ToString(), Name = "Test Ethernet", NetworkType = "Ethernet",
            Status = "Up", IPv4 = "192.168.1.160" };
        choices.Add(lan);
        outputMode.SelectedIndex = 0;
        targets.SelectedItem = null;
        targets.SelectedItem = lan;
        if (outputMode.SelectedIndex != 2 || targets.SelectedItem != lan)
            throw new InvalidOperationException("A fixed LAN target must automatically select Static Gateway");
        outputMode.SelectedIndex = 1;
        if (outputMode.SelectedIndex != 1 || targets.SelectedItem != lan)
            throw new InvalidOperationException("Explicit ICS selection must remain available");
        // Exercise the actual Exit settings file and reload it without starting networking.
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        object CallRoute(string method, params object[] args) =>
            typeof(MainWindow).GetMethod(method, hidden).Invoke(window, args);
        var editor = (TextBox)window.FindName("GatewayIpBox");
        editor.Text = "192.168.1.161";
        if (outputMode.SelectedIndex != 2 || targets.SelectedItem != lan)
            throw new InvalidOperationException("Editing a gateway must select NAT on the same target");
        CallRoute("SaveGateway", lan, editor.Text);
        var otherLan = new AdapterRow { Id = Guid.NewGuid().ToString(), Name = "Other Ethernet",
            NetworkType = "Ethernet", IPv4 = "192.168.8.1", Status = "Up" };
        choices.Add(otherLan);
        targets.SelectedItem = otherLan;
        if (editor.Text != otherLan.IPv4) throw new InvalidOperationException("Gateway leaked between adapters");
        lan.IPv4 = "192.168.137.1";
        targets.SelectedItem = lan;
        if (editor.Text != "192.168.1.161") throw new InvalidOperationException("Saved gateway lost after ICS");
        choices.Remove(otherLan);
        lan.IPv4 = editor.Text = "192.168.1.160";
        CallRoute("SaveGateway", lan, editor.Text);
        outputMode.SelectedIndex = 1;
        lan.IPv4 = "192.168.137.1";
        if (!(bool)CallRoute("ResolveWiredMode", lan) || outputMode.SelectedIndex != 2 ||
            editor.Text != "192.168.1.160" || targets.SelectedItem != lan)
            throw new InvalidOperationException("Saved .1.160 must override ICS on .137.1 without retyping");
        editor.Clear();
        if ((bool)CallRoute("ResolveWiredMode", lan) || outputMode.SelectedIndex != 1)
            throw new InvalidOperationException("Clearing the gateway must allow automatic ICS");
        lan.IPv4 = editor.Text = "192.168.1.160";
        outputMode.SelectedIndex = 1;
        var inputs = (ComboBox)window.FindName("AdapterSelector");
        var upstreams = (ObservableCollection<AdapterRow>)inputs.ItemsSource;
        var originalSource = inputs.SelectedItem;
        var wan = new AdapterRow { Id = Guid.NewGuid().ToString(), Name = "Test Wi-Fi", Status = "Up",
            NetworkType = "Wireless80211", IPv4 = "192.168.2.15", DefaultGatewayIPv4 = "192.168.2.201" };
        upstreams.Add(wan);
        inputs.SelectedItem = wan;
        var activeField = typeof(MainWindow).GetField("_ethernetSharingActive", hidden);
        var nat = typeof(MainWindow).GetField("_staticGateway", hidden).GetValue(window);
        var worker = nat.GetType().GetField("_worker", hidden);
        var address = nat.GetType().GetProperty("Gateway");
        var preferences = typeof(MainWindow).GetField("_engineSettings", hidden);
        object Setting(string name) => preferences.FieldType.GetProperty(name).GetValue(preferences.GetValue(window));
        void ReloadRoute()
        {
            preferences.SetValue(window, null);
            CallRoute("LoadEngineSettings");
        }
        using (var simulatedWorker = new System.Diagnostics.Process())
        {
            worker.SetValue(nat, simulatedWorker);
            address.SetValue(nat, lan.IPv4);
            activeField.SetValue(window, true);
            CallRoute("RememberSession", false);
            worker.SetValue(nat, null);
            address.SetValue(nat, null);
            activeField.SetValue(window, false);
        }
        ReloadRoute();
        if (!(bool)Setting("ResumeSharing") || (string)Setting("GatewayAddress") != lan.IPv4 ||
            (string)Setting("TargetAdapterId") != lan.Id || (string)Setting("InternetAdapterId") != wan.Id ||
            !(bool)CallRoute("RestoreRouteSelection", wan, lan) || outputMode.SelectedIndex != 2)
            throw new InvalidOperationException("Exit/reload must preserve the running static route");
        if (((TextBlock)window.FindName("RoutingSourceAddress")).Text != wan.IPv4 ||
            ((TextBlock)window.FindName("RoutingTargetAddress")).Text != lan.IPv4)
            throw new InvalidOperationException("Routing overview must distinguish WAN and LAN addresses");
        lan.IPv4 = "192.168.137.1";
        if ((bool)CallRoute("RestoreRouteSelection", wan, lan) || outputMode.SelectedIndex != 2)
            throw new InvalidOperationException("A changed LAN IP must pause resume without falling back to ICS");
        outputMode.SelectedIndex = 1;
        activeField.SetValue(window, true);
        CallRoute("RememberSession", false);
        activeField.SetValue(window, false);
        ReloadRoute();
        lan.IPv4 = "192.168.1.160";
        if ((bool)Setting("ResumeSharing") || (bool)CallRoute("RestoreRouteSelection", wan, lan) ||
            outputMode.SelectedIndex != 2)
            throw new InvalidOperationException("Saved ICS must never overwrite a fixed LAN on restart");
        Console.WriteLine("Static gateway exit/reload and ICS fallback checks passed");
        inputs.SelectedItem = originalSource;
        upstreams.Remove(wan);
        targets.SelectedItem = originalTarget;
        choices.Remove(lan);
        outputMode.SelectedIndex = initialMode;
        var master = (CheckBox)window.FindName("WebsiteFiltersToggle");
        foreach (var enabled in new[] { false, true })
        {
            master.IsChecked = enabled;
            master.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            var status = ((TextBlock)window.FindName("WebsiteBlockStatusText")).Text;
            if (status.Contains("paused") == enabled) throw new InvalidOperationException("Website toggle status: " + status);
        }
        window.WindowState = WindowState.Normal;
        CheckTables(window);
        int rendered = 0;
        foreach (var (width, height) in new[] { (1366, 768), (1000, 620) })
        {
            window.Width = width;
            window.Height = height;
            for (int i = 0; i < pages.Length; i++)
            {
                nav.SelectedIndex = i;
                window.UpdateLayout();
                var view = (Grid)window.FindName(pages[i] + "ContentGrid");
                if (!view.IsVisible || view.ActualWidth < 600 || view.ActualHeight < 350)
                    throw new InvalidOperationException(pages[i] + " has no usable layout");
                if (pages[i] == "Devices")
                {
                    foreach (var name in new[] { "ManagementDeviceQuotaUnitCombo", "ManagementQuotaPeriodCombo" })
                    {
                        var combo = (ComboBox)window.FindName(name);
                        combo.ApplyTemplate();
                        var toggle = (System.Windows.Controls.Primitives.ToggleButton)combo.Template.FindName("DropDownToggle", combo);
                        toggle.ApplyTemplate();
                        var arrow = (Border)toggle.Template.FindName("ArrowButtonBorder", toggle);
                        if (arrow.CornerRadius.TopRight <= 0 || arrow.CornerRadius.BottomRight <= 0)
                            throw new InvalidOperationException(name + " square arrow edge");
                    }
                }
                if (pages[i] == "Reports")
                {
                    var tabs = (TabControl)window.FindName("ReportsTabs");
                    for (int tab = 0; tab < tabs.Items.Count; tab++)
                    {
                        tabs.SelectedIndex = tab;
                        window.UpdateLayout();
                        CheckVisibleTableWidths(window);
                    }
                }
                CheckVisibleTableWidths(window);
                var frame = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                frame.Render((Visual)window.Content);
                rendered++;
                Console.WriteLine($"Light {width} {pages[i]} rendered");
            }
        }
        nav.SelectedIndex = 2;
        window.UpdateLayout();
        var devices = (DataGrid)window.FindName("AllDevicesGrid");
        var deviceView = (ListCollectionView)devices.ItemsSource;
        var rows = (ObservableCollection<DeviceRow>)deviceView.SourceCollection;
        var reconcile = typeof(MainWindow).GetMethod("ReconcileRows", BindingFlags.Static | BindingFlags.NonPublic);
        void Scan(long used) => reconcile.Invoke(null, new object[] { rows, new DeviceRow[]
        {
            new() { MacAddress = "02:00:00:00:00:01" },
            new() { MacAddress = "02:00:00:00:00:02", DeviceType = "Zed" },
            new() { MacAddress = "02:00:00:00:00:03", DeviceType = "Ahmed", MonthlyBytes = used }
        } });
        Scan(1);
        var first = (DeviceRow)devices.Items[0];
        if (first.DeviceType != "Ahmed" || !((DeviceRow)devices.Items[2]).IsUnknown)
            throw new InvalidOperationException("Expected alphabetical names followed by unknown clients");
        devices.SelectedItem = first;
        int changes = 0;
        rows.CollectionChanged += (_, _) => changes++;
        Scan(2);
        if (changes != 0 || devices.SelectedItem != first || first.MonthlyBytes != 2)
            throw new InvalidOperationException("Updating usage should preserve selection and row identity");
        deviceView.SortDescriptions.Clear();
        deviceView.SortDescriptions.Add(new(nameof(DeviceRow.MacAddress), System.ComponentModel.ListSortDirection.Ascending));
        Scan(3);
        if (!((DeviceRow)devices.Items[0]).IsUnknown)
            throw new InvalidOperationException("Polling must preserve manual sorts");
        Console.WriteLine("Device ordering and in-place updates passed");
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var state = typeof(MainWindow).GetField("_quotaState", flags).GetValue(window);
        T Read<T>(string key) => (T)state.GetType().GetProperty(key).GetValue(state);
        var engine = (TrafficEngine)typeof(MainWindow).GetField("_trafficEngine", flags).GetValue(window);
        var calendar = Read<DeviceCalendarUsage>("Calendar");
        foreach (var row in rows)
        {
            calendar.Monthly[row.MacAddress] = 747;
            Read<Dictionary<string, string>>("DeviceQuotaPeriods")[row.MacAddress] = "Monthly";
            Read<Dictionary<string, long>>("DeviceQuotaPeriodUsedBytes")[row.MacAddress] = 747;
            engine.SetDeviceInternetEnabled(row.MacAddress, row == first);
            engine.SetDeviceQuota(row.MacAddress, 100, true);
            engine.SetDeviceQuotaUsedBytes(row.MacAddress, 747);
        }
        typeof(MainWindow).GetMethod("UpdateDeviceRowsFromEngine", flags).Invoke(window, null);
        if (first.MonthlyBytes != 747 || first.InternetEnabled || !first.QuotaExceeded)
            throw new InvalidOperationException("Exhausted device should be OFF");
        typeof(MainWindow).GetMethod("ResetMonthlyUsage", flags).Invoke(window, null);
        if (calendar.Monthly.Count != 0 || rows.Any(row => row.MonthlyBytes != 0 || row.QuotaExceeded ||
            row.InternetEnabled != (row == first)) || Read<Dictionary<string, long>>("DeviceQuotaPeriodUsedBytes").Values.Any(v => v != 0))
            throw new InvalidOperationException("Monthly reset must refresh all clients and preserve approvals");
        Console.WriteLine("Monthly device reset passed");
        devices.ItemsSource = new[] { new HotspotManager.Models.DeviceRow { DeviceType = "Test client", IpAddress = "192.168.137.2",
            MacAddress = "02:00:00:00:00:01", IsOnline = true } };
        window.UpdateLayout();
        CheckVisibleTableWidths(window);
        var initialWidths = devices.Columns.Select(column => column.Width).ToArray();
        typeof(MainWindow).GetMethod("FreezeResponsiveColumnsForResize", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { devices });
        if (devices.Columns.Any(column => !column.Width.IsAbsolute)) throw new InvalidOperationException("Resize must preserve neighbouring columns");
        devices.Columns[0].Width = new DataGridLength(devices.ActualWidth + 200);
        // DataGrid defers column remeasurement to a dispatcher operation.
        window.Dispatcher.Invoke(() => window.UpdateLayout(), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        var scroller = devices.Template.FindName("DG_ScrollViewer", devices) as ScrollViewer ?? FindVisual<ScrollViewer>(devices);
        if (scroller == null || scroller.ScrollableWidth < 1)
            throw new InvalidOperationException($"Resized column must allow horizontal scrolling: width={devices.ActualWidth} columns={devices.Columns.Sum(c => c.ActualWidth)} extent={scroller?.ExtentWidth} viewport={scroller?.ViewportWidth}");
        for (int i = 0; i < initialWidths.Length; i++) devices.Columns[i].Width = initialWidths[i];
        Console.WriteLine($"{rendered} WPF view checks passed");
        ((Button)window.FindName("ExitButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (window.IsVisible || app.Windows.OfType<MainWindow>().Any())
            throw new InvalidOperationException("Exit should close the window completely");
    }
}
