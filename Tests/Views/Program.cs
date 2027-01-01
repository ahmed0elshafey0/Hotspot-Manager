using HotspotManager.Controls;
using HotspotManager.Engine;
using HotspotManager.Services;
using System.Diagnostics;
using System.IO;
using HotspotManager.Models;
using System.Collections.ObjectModel;
using System.Windows.Data;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HotspotManager;

internal static class ViewChecks
{
    private static readonly string[] TableNames = ["HomeConnectedDevicesGrid", "DevicesGrid", "AllDevicesGrid",
        "SessionsReportGrid", "EventsReportGrid", "SiteVisitsReportGrid", "QuotaAlertsReportGrid",
        "UsageByDeviceReportGrid", "TopDomainsReportGrid", "WebsiteBlockRulesGrid", "DeviceGroupList", "PolicyList"];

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
            if (table.GridLinesVisibility != DataGridGridLinesVisibility.All ||
                table.HorizontalGridLinesBrush.Opacity > 0.15 || table.VerticalGridLinesBrush.Opacity > 0.15)
                throw new InvalidOperationException(name + " missing subtle cell dividers");
            if (table.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled || table.Columns.Any(column => column.Width.IsAuto))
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
                var centered = root is Grid meter && column.SortMemberPath == "QuotaPercent"
                    ? !meter.Children.OfType<Border>().Any() && meter.Children.OfType<TextBlock>().Single() is TextBlock caption && caption.Background == null &&
                      caption.TextAlignment == TextAlignment.Center && caption.VerticalAlignment == VerticalAlignment.Center &&
                      meter.Children.OfType<ProgressBar>().Count() == 1
                    : root is TextBlock label ? label.TextAlignment == TextAlignment.Center :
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
        // DataGrid queues star-width redistribution at Render priority when a
        // hidden tab returns at a different width. Measure the displayed frame.
        window.Dispatcher.Invoke(window.UpdateLayout, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        foreach (var name in TableNames)
        {
            var table = (DataGrid)window.FindName(name);
            if (!table.IsVisible || table.ActualWidth < 1) continue;
            var view = FindVisual<ScrollViewer>(table);
            var occupied = table.Columns.Where(c => c.Visibility == Visibility.Visible).Sum(c => c.ActualWidth);
            if (view != null && view.ViewportWidth > 0 && (view.ScrollableWidth > 2 || Math.Abs(occupied - view.ViewportWidth) > 6))
                throw new InvalidOperationException($"{name}: horizontal overflow at default widths ({view.ScrollableWidth}) viewport {view.ViewportWidth}, columns {string.Join(",", table.Columns.Select(c => $"{c.Width.Value}*={c.ActualWidth}"))}");
        }
    }

    private static void RunInstanceProbe(string key, string mode = "--activation-probe")
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(ViewChecks).Assembly.Location);
        start.ArgumentList.Add(mode);
        start.ArgumentList.Add(key);
        using var child = Process.Start(start) ?? throw new InvalidOperationException("Could not start instance probe");
        if (!child.WaitForExit(10000))
        {
            child.Kill();
            throw new InvalidOperationException("Instance probe did not exit");
        }
        if (child.ExitCode != 0)
            throw new InvalidOperationException("Instance probe failed: " + mode + " " + child.ExitCode);
    }

    private static void CheckSingleInstance()
    {
        var key = "HotspotManager.CI." + Guid.NewGuid().ToString("N");
        using var received = new AutoResetEvent(false);
        using (var primary = new SingleInstanceCoordinator(key))
        {
            if (!primary.TryAcquire()) throw new InvalidOperationException("First launch must own the instance lock");
            primary.StartListening(() => received.Set());
            // Exercise the real Windows mutex and activation pipe across process boundaries.
            for (var i = 0; i < 3; i++)
            {
                RunInstanceProbe(key);
                if (!received.WaitOne(2000))
                    throw new InvalidOperationException("Repeated launch did not activate the original instance");
            }
        }
        RunInstanceProbe(key, "--owner-probe");
        Console.WriteLine("Single-instance lock, repeated activation and restart passed");
    }

    [STAThread]
    public static void Main(string[] args)
    {
        // The real window initializes per-user storage. Only run on the disposable CI desktop.
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") throw new InvalidOperationException("CI only");
        if (args is ["--activation-probe", var probeKey])
        {
            using var secondary = new SingleInstanceCoordinator(probeKey);
            Environment.ExitCode = secondary.TryAcquire() ? 2 : secondary.RequestActivation() ? 0 : 3;
            return;
        }
        if (args is ["--owner-probe", var ownerKey])
        {
            using var successor = new SingleInstanceCoordinator(ownerKey);
            Environment.ExitCode = successor.TryAcquire() ? 0 : 4;
            return;
        }
        CheckSingleInstance();
        var leaseKey = "RoutePilot.Test." + Guid.NewGuid().ToString("N");
        using (var firstLease = EngineLease.TryAcquire(leaseKey) ?? throw new Exception("Missing engine lease"))
            if (EngineLease.TryAcquire(leaseKey)!=null) throw new Exception("Duplicate engine allowed");
        using (var nextLease = EngineLease.TryAcquire(leaseKey) ?? throw new Exception("Engine restart refused")) { }
        Console.WriteLine("Machine-wide engine lease and restart passed");
        var portable=StartupTask.Resolve(Environment.ProcessPath!);
        if (portable.RunLevel!=0 || !portable.Arguments.Contains("-Verb RunAs"))
            throw new Exception("Custom path must request UAC");
        if (Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")=="github-hosted")
        {
            // Check the real scheduler on a disposable Windows runner without launching any action.
            var probe = "RoutePilot.Test."+Guid.NewGuid().ToString("N");
            dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true)!)!;
            scheduler.Connect();
            dynamic folder = scheduler.GetFolder(@"\");
            try
            {
                StartupTask.Configure(true,probe);
                StartupTask.Configure(true,probe);
                dynamic task = folder.GetTask(probe).Definition;
                if (task.Principal.RunLevel!=0 || task.Actions.Count!=1 || task.Triggers.Count!=1 ||
                    task.Actions[1].Arguments!=portable.Arguments)
                    throw new Exception("Unexpected logon task");
            }
            finally { StartupTask.Configure(false,probe); }
            Console.WriteLine("Custom startup task registration, update and removal passed");
        }
        StorageChecks.Run();
        Task.Run(IcsChecks.Run).GetAwaiter().GetResult();
        Task.Run(IconChecks.Run).GetAwaiter().GetResult();
        Task.Run(WebChecks.Run).GetAwaiter().GetResult();
        var app = new App();
        app.InitializeComponent();
        // WPF schedules Startup on its dispatcher. Let the production App create the only window.
        app.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var assembly = typeof(MainWindow).Assembly;
        var window = app.MainWindow as MainWindow ?? throw new InvalidOperationException("Application startup did not create a main window");
        if (app.Windows.OfType<MainWindow>().Count() != 1)
            throw new InvalidOperationException("Application startup must create exactly one main window");
        if (((CheckBox)window.FindName("AutoDownloadCheckBox")).IsChecked!=false ||
            ((Button)window.FindName("PendingUpdateNotice")).Visibility!=Visibility.Collapsed)
            throw new Exception("Auto download must be opt-in and no unverified pending notice may appear");
        var monitorCheck=new MonitorWindow(()=>new MeterReading(false,false,null,null,null,"Test",0,0,0,[],[]),()=>[],(_,_)=>throw new Exception("Unexpected outage")) { Owner=window };
        monitorCheck.Show();
        if (((CheckBox)monitorCheck.FindName("Probes")).IsChecked!=false) throw new Exception("Probes must start disabled");
        monitorCheck.Close();
        var searchCheck=new SearchWindow([new SearchEntry("Phone","192.0.2.8",()=>{},"هاتف"),
            new SearchEntry("Updates","Settings",()=>{},"تنزيل")]) { Owner=window };
        searchCheck.Show();
        var lookup=(TextBox)searchCheck.FindName("Query");
        var matches=(ListBox)searchCheck.FindName("Hits");
        lookup.Text="هاتف 192.0";
        if(matches.Items.Count!=1 || ((SearchEntry)matches.Items[0]).Title!="Phone")throw new Exception("Multilingual lookup");
        lookup.Text="SETTINGS";
        if(matches.Items.Count!=1 || ((SearchEntry)matches.Items[0]).Title!="Updates")throw new Exception("Settings lookup");
        searchCheck.Close();
        Console.WriteLine("Global search across Arabic, IP and settings passed");
        var topology=new TopologyWindow(()=>new LogicalNetwork("WAN","192.0.2.1","LAN",true,
            [new MapClient("Phone","02:00:00:00:00:01","192.0.2.3",true,"2 Mbps","2 MB","10 MB","Family","Day",true),
             new MapClient("Desktop","02:00:00:00:00:02","192.0.2.4",false,"—","0 MB","10 MB","Lab","Guest",false)])) { Owner=window };
        topology.Show();
        var canvasMap=(Canvas)topology.FindName("Map");
        Button[] Cards()=>canvasMap.Children.OfType<Button>().ToArray();
        if(Cards().Length!=2)throw new Exception("Topology card count");
        ((TextBox)topology.FindName("Search")).Text="family";
        Cards().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!((TextBlock)topology.FindName("Detail")).Text.Contains("192.0.2.3"))throw new Exception("Topology selection");
        ((CheckBox)topology.FindName("Online")).IsChecked=true;
        ((TextBox)topology.FindName("Search")).Text="";
        if(Cards().Length!=1)throw new Exception("Online filter");
        var zoom=(ScaleTransform)canvasMap.LayoutTransform;
        double initialScale=zoom.ScaleX;
        ((Button)topology.FindName("Larger")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(zoom.ScaleX<=initialScale)throw new Exception("Map zoom");
        topology.Close();
        Console.WriteLine("Logical map, search, device details, online filter and zoom passed");
        var groupFixture = new GroupPolicies();
        var memberDevice=new DeviceRow { DeviceType="Fixture", MacAddress="02:00:00:00:11:22" };
        var groupDevices=new List<DeviceRow> { memberDevice };
        var groupEditor = new GroupsEditor(()=>groupFixture,()=>groupDevices,
            edit=>edit(groupFixture));
        ((TextBox)groupEditor.FindName("GroupName")).Text="Family";
        var editorTabs = (TabControl)groupEditor.FindName("EditorTabs");
        editorTabs.SelectedIndex=1;
        ((TextBox)groupEditor.FindName("ProfileName")).Text="Standard";
        ((TextBox)groupEditor.FindName("DownRate")).Text="5";
        ((TextBox)groupEditor.FindName("UpRate")).Text="2";
        ((Button)groupEditor.FindName("SaveProfile")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        editorTabs.SelectedIndex=0;
        var speedProfiles=(ComboBox)groupEditor.FindName("Profiles");
        speedProfiles.SelectedIndex=1;
        var profileLabelText=speedProfiles.SelectedItem.ToString();
        if (!profileLabelText.Contains("Standard") || !profileLabelText.Contains("↓ 5") || !profileLabelText.Contains("↑ 2") || profileLabelText.Contains("Id") ||
            ((TextBox)groupEditor.FindName("GroupName")).Text!="Family") throw new Exception("Speed profile display or lost draft");
        ((TextBox)groupEditor.FindName("Quota")).Text="200";
        ((CheckBox)groupEditor.FindName("Shared")).IsChecked=true;
        ((CheckBox)groupEditor.FindName("ShareSpeed")).IsChecked=true;
        ((ComboBox)groupEditor.FindName("MemberSearch")).SelectedIndex=0;
        if(((DataGrid)groupEditor.FindName("Members")).Items.Count!=1) throw new Exception("Group member picker");
        var memberGrid=(DataGrid)groupEditor.FindName("Members");
        var saveGroupButton=(Button)groupEditor.FindName("Save");
        groupDevices.Clear();
        groupEditor.SyncDevices();
        if (saveGroupButton.IsEnabled || ((DeviceRow)memberGrid.Items[0]).MacAddress!=memberDevice.MacAddress ||
            ((DeviceRow)memberGrid.Items[0]).MonthlyUsageText!="—") throw new Exception("Unavailable member silently dropped");
        groupDevices.Add(memberDevice);
        groupEditor.SyncDevices();
        if (!saveGroupButton.IsEnabled || memberGrid.Items[0]!=memberDevice ||
            ((TextBox)groupEditor.FindName("Quota")).Text!="200") throw new Exception("Group draft lost on member recovery");
        var memberFilter = (TextBox)groupEditor.FindName("MemberFilter");
        memberFilter.Text = "no-such-member";
        if (((DataGrid)groupEditor.FindName("Members")).Items.Count != 0)
            throw new Exception("Member filter did not narrow the results");
        ((Button)groupEditor.FindName("Save")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (groupFixture.For("02:00:00:00:11:22")?.Allowance!=200*1024*1024) throw new Exception("Group editor");

        if (!groupFixture.Groups.Single().ShareSpeed || groupFixture.Groups.Single().ProfileId!=groupFixture.Profiles.Single().Id) throw new Exception("Profile assignment");
        var sampleBytes=(long)(3674.4m*1048576m);
        groupFixture.Groups[0]=groupFixture.Groups[0] with { Used=sampleBytes,Allowance=5000L*1048576 };
        groupEditor.SelectSearchResult(groupFixture.Groups[0].Id,null);
        if(!((TextBlock)groupEditor.FindName("Summary")).Text.Contains(MainWindow.FormatUsage(sampleBytes)+" / "+MainWindow.FormatUsage(5000L*1048576)))
            throw new Exception("Group and device must use identical units");
        groupEditor.SelectSearchResult(null,groupFixture.Profiles.Single().Id);
        if (editorTabs.SelectedIndex!=1 || ((Button)groupEditor.FindName("DeleteProfile")).IsEnabled)
            throw new Exception("Assigned profile search and deletion guard");
        if (groupEditor.SuspendDraft()) throw new Exception("Clean policy mistaken for a draft");
        var draftName = (TextBox)groupEditor.FindName("ProfileName");
        draftName.Text = "Unpublished";
        if (!groupEditor.SuspendDraft()) throw new Exception("Unsaved speed profile lost");
        groupFixture.Groups[0]=groupFixture.Groups[0] with { Used=sampleBytes+128 };
        groupEditor.ResumeDraft();
        groupEditor.SelectSearchResult(null, groupFixture.Profiles.Single().Id);
        if (!editorTabs.IsEnabled || draftName.Text!="Unpublished" || !groupEditor.SuspendDraft())
            throw new Exception("Usage update or search discarded an edit");
        groupFixture.Profiles[0]=groupFixture.Profiles[0] with { Down=7 };
        groupEditor.ResumeDraft();
        if (editorTabs.IsEnabled || draftName.Text!="Unpublished" ||
            ((FrameworkElement)groupEditor.FindName("ConflictPanel")).Visibility!=Visibility.Visible)
            throw new Exception("Stale policy draft not protected");
        Console.WriteLine("Group editor saved shared allowance, preserved drafts and detected configuration conflicts");
        var nav = (ListBox)window.FindName("MainTabControl");
        var pages = new[] { "Home", "Hotspot", "Devices", "Reports", "WebsiteBlocking", "About" };
        if (window.WindowState != WindowState.Maximized || window.FindName("ThemeSelector") is not ListBox themes || themes.Items.Count != 4)
            throw new InvalidOperationException("Expected maximized startup with four themes");
        if (themes.SelectedIndex != 3 || ((CornerRadius)app.Resources["Radius12"]).TopLeft != 4)
            throw new InvalidOperationException("Expected Redwood on a new profile");
        themes.SelectedIndex = 0; // Validate the Mint palette independently of startup defaults.
        string[] allowed = ["#FFE5EEE4", "#FFF6F4E8", "#FFC0E1D2", "#FFAD6046", "#FF316749",
            "#FF2E4F4F", "#FF2C3333", "#FF0E8388", "#FFAE445A", "#FFFA932C", "#FFFFFFFF", "#FF000000"];
        foreach (var key in app.Resources.Keys.OfType<string>().Where(k => k.EndsWith("Brush")))
        {
            var hex = ((SolidColorBrush)app.Resources[key]).Color.ToString();
            if (key=="MatchTextBrush" && hex=="#FF994800" || key=="ObservationBrush" && hex=="#FF595E64") continue;
            if (!allowed.Contains(hex)) throw new InvalidOperationException($"Unexpected light brush {key} {hex}");
        }
        window.WindowState = WindowState.Maximized;
        window.WindowState = WindowState.Minimized;
        window.ShowInTaskbar = false;
        window.Hide();
        RunInstanceProbe(SingleInstanceCoordinator.ApplicationKey);
        app.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        if (!window.IsVisible || !window.ShowInTaskbar || window.WindowState != WindowState.Maximized ||
            app.Windows.OfType<MainWindow>().Count() != 1)
            throw new InvalidOperationException("Activation must restore the same hidden/maximized window");
        if (!window.Title.Contains(assembly.GetName().Version.ToString(3)) || window.FindName("ExitButton") is not Button)
            throw new InvalidOperationException("Expected a visible version and Exit button");
        var hotspotSecret = (PasswordBox)window.FindName("PasswordBox");
        if (hotspotSecret.Password.Length != 0) throw new Exception("Fresh profile has a shared hotspot password");
        var privateFixture = Guid.NewGuid().ToString("N");
        hotspotSecret.Password = privateFixture;
        var outputMode = (ComboBox)window.FindName("OutputModeCombo");
        var initialMode = outputMode.SelectedIndex;
        var overview = (Border)window.FindName("RoutingOverviewCard");
        var dnsCard = (Border)window.FindName("RoutingDnsCard");
        var quotaCard = (Border)window.FindName("HotspotQuotaCard");
        if (overview.Parent != quotaCard.Parent || dnsCard.Parent == overview.Parent ||
            ((StackPanel)overview.Parent).Children[0] != overview ||
            ((StackPanel)dnsCard.Parent).Children[2] != dnsCard)
            throw new InvalidOperationException("Unexpected routing card positions");
        foreach (int mode in new[] { 0, 1, 0 })
        {
            outputMode.SelectedIndex = mode;
            if (quotaCard.Visibility != (mode == 0 ? Visibility.Visible : Visibility.Collapsed))
                throw new InvalidOperationException("Quota card must follow Wi-Fi output only");
        }
        outputMode.SelectedIndex = 1;
        if (outputMode.Items.Count != 2 || (outputMode.SelectedItem as ComboBoxItem)?.Content?.ToString() != "Ethernet Sharing (ICS)" ||
            ((FrameworkElement)window.FindName("EthernetSharingControlsPanel")).Visibility != Visibility.Visible)
            throw new InvalidOperationException("ICS must expose wired sharing controls");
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
        if (outputMode.SelectedIndex != 1 || targets.SelectedItem != lan)
            throw new InvalidOperationException("A wired target must select ICS");
        outputMode.SelectedIndex = 1;
        if (outputMode.SelectedIndex != 1 || targets.SelectedItem != lan)
            throw new InvalidOperationException("Explicit ICS selection must remain available");
        // Exercise the actual Exit settings file and reload it without starting networking.
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        object CallRoute(string method, params object[] args) =>
            typeof(MainWindow).GetMethod(method, hidden).Invoke(window, args);
        var editor = (TextBox)window.FindName("GatewayIpBox");
        editor.Text = "192.168.1.161";
        if (outputMode.SelectedIndex != 1 || targets.SelectedItem != lan)
            throw new InvalidOperationException("Editing a gateway must keep ICS on the same target");
        var badge = (Button)window.FindName("RoutingIndicator");
        var stateLabel = (TextBlock)window.FindName("RoutingIndicatorText");
        foreach (var (starting, running, label) in new[] { (true, false, "Starting…"), (false, true, "Routing active"), (false, false, "Routing off") })
        {
            CallRoute("ShowRouteState", starting, running);
            if (((SolidColorBrush)badge.Background).Color.ToString() != (starting ? "#FFFA932C" : running ? "#FF176648" : "#FFAE445A"))
                throw new InvalidOperationException("Unexpected routing indicator color");
            if (stateLabel.Text != label) throw new InvalidOperationException("Routing state: " + stateLabel.Text);
        }
        badge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (nav.SelectedIndex != 1) throw new InvalidOperationException("Routing shortcut");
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
        if (outputMode.SelectedIndex != 1 ||
            editor.Text != "192.168.1.160" || targets.SelectedItem != lan)
            throw new InvalidOperationException("Saved .1.160 must override ICS on .137.1 without retyping");
        editor.Clear();
        if (outputMode.SelectedIndex != 1)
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
        var preferences = typeof(MainWindow).GetField("_engineSettings", hidden);
        object Setting(string name) => preferences.FieldType.GetProperty(name).GetValue(preferences.GetValue(window));
        void ReloadRoute()
        {
            preferences.SetValue(window, null);
            CallRoute("LoadEngineSettings");
        }
        activeField.SetValue(window, true);
        CallRoute("SaveRunningRoute");
        activeField.SetValue(window, false);
        ReloadRoute();
        var encrypted = (string)Setting("ProtectedPassword");
        if (string.IsNullOrEmpty(encrypted) || System.Text.Encoding.UTF8.GetString(
            System.Security.Cryptography.ProtectedData.Unprotect(Convert.FromBase64String(encrypted), null,
              System.Security.Cryptography.DataProtectionScope.CurrentUser)) != privateFixture)
            throw new Exception("Saved hotspot credential did not survive protected reload");
        Console.WriteLine("Blank hotspot default and protected custom password persistence passed");
        lan.IPv4 = "192.168.137.1";
        targets.SelectedItem = null;
        if (!(bool)Setting("ResumeSharing") || (string)Setting("GatewayAddress") != "192.168.1.160" ||
            (bool)CallRoute("RestoreRouteSelection", wan, lan) || outputMode.SelectedIndex != 1 ||
            editor.Text != "192.168.1.160" || ((TextBlock)window.FindName("RoutingTargetAddress")).Text != lan.IPv4)
            throw new InvalidOperationException("Restore the saved ICS gateway separately from the live address");
        if(CallRoute("FindAdapterById","{"+wan.Id+"}")!=wan) throw new Exception("Adapter GUID formatting changed");
        var restoring=typeof(MainWindow).GetField("_restoringRoute",hidden);
        restoring.SetValue(window,true);
        // Only exercise selector restoration, never start ICS or touch a physical adapter.
        if ((bool)CallRoute("RestoreRouteSelection",wan,null) ||
            (bool)CallRoute("RestoreRouteSelection",null,lan) ||
            !(bool)CallRoute("RestoreRouteSelection",wan,lan))
            throw new Exception("Saved wired selection did not recover after adapter loss");
        CallRoute("ClearResume");
        if(!(bool)Setting("ResumeSharing")) throw new Exception("A transient startup failure erased resume intent");
        restoring.SetValue(window,false);
        using (var script = typeof(MainWindow).Assembly.GetManifestResourceStream("RoutePilot.Dhcp"))
            if (script == null || script.Length == 0) throw new Exception("DHCP resource missing");
        var dhcpPermission = (CheckBox)window.FindName("PermitDhcp");
        dhcpPermission.IsChecked = true;
        var routeToken = (Guid)CallRoute("CurrentRouteToken");
        var originalId = wan.Id;
        wan.Id = Guid.NewGuid().ToString();
        if (routeToken == (Guid)CallRoute("CurrentRouteToken")) throw new Exception("Same-name adapter accepted stale confirmation");
        if (dhcpPermission.IsChecked == true) throw new Exception("DHCP permission survived adapter replacement");
        wan.Id = originalId;
        var beforeDisconnect=(Guid)CallRoute("CurrentRouteToken");
        wan.Status="Down";
        var unplugged=(Guid)CallRoute("CurrentRouteToken");
        wan.Status="Up";
        if(beforeDisconnect==unplugged||beforeDisconnect==(Guid)CallRoute("CurrentRouteToken")||
            (bool)CallRoute("RouteStillReviewed",unplugged))
            throw new Exception("Cable cycle accepted stale network review");
        var routeGate=(SemaphoreSlim)typeof(MainWindow).GetField("_routeGate",hidden).GetValue(window);
        if(!routeGate.Wait(0))throw new Exception("Unexpected active route");
        try
        {
            Func<Task> unexpected=()=>throw new Exception("Concurrent change executed");
            if(!((Task)CallRoute("RunRouteChangeAsync",unexpected)).IsCompletedSuccessfully)
                throw new Exception("Concurrent change queued");
        }
        finally {routeGate.Release();}
        CallRoute("SetRouteWaiting", true);
        var cancelRestore = (Button)window.FindName("CancelRestoreButton");
        if (stateLabel.Text != "Waiting to retry…" || cancelRestore.Visibility != Visibility.Visible)
            throw new Exception("Missing startup retry feedback");
        CallRoute("CancelRouteRestore");
        ReloadRoute();
        if ((bool)Setting("ResumeSharing") || !(bool)Setting("RestoreRouting") ||
            (string)Setting("GatewayAddress") != "192.168.1.160" || cancelRestore.Visibility != Visibility.Collapsed)
            throw new Exception("Cancelling a pending start changed future restore preferences or gateway");
        Console.WriteLine("Saved route wait, cancellation and adapter identity checks passed");
        Console.WriteLine("ICS gateway exit/reload checks passed");
        choices.Add(wan);
        outputMode.SelectedIndex = 0;
        window.UpdateLayout();
        var gatewayPanel = (FrameworkElement)window.FindName("GatewayEditor");
        var wifiPanel = (FrameworkElement)window.FindName("WifiHotspotOutputPanel");
        if (!((Button)window.FindName("RepairDhcpButton")).IsEnabled || targets.SelectedItem != wan || gatewayPanel.Visibility != Visibility.Collapsed ||
            wifiPanel.Visibility != Visibility.Visible || !wifiPanel.IsEnabled || outputMode.SelectedIndex != 0)
            throw new InvalidOperationException($"Wi-Fi switch: mode={outputMode.SelectedIndex}, target={(targets.SelectedItem as AdapterRow)?.Name}, gateway={gatewayPanel.Visibility}, panel={wifiPanel.Visibility}, enabled={wifiPanel.IsEnabled}");
        ((CheckBox)window.FindName("WifiCompatibility")).IsChecked = true;
        CallRoute("RememberSession", true);
        ReloadRoute();
        if ((bool)Setting("EthernetMode") || !(bool)Setting("WifiCompatibility") ||
            !(bool)CallRoute("RestoreRouteSelection", wan, lan) || targets.SelectedItem == lan || outputMode.SelectedIndex != 0)
            throw new InvalidOperationException("A stale Ethernet target must not hijack restored Wi-Fi");
        CallRoute("ClearResume");
        ReloadRoute();
        if ((bool)Setting("ResumeSharing")) throw new Exception("A stopped route must stay off after a restart");
        choices.Remove(wan);
        Console.WriteLine("Ethernet to Wi-Fi switch and compatibility mode checks passed");
        inputs.SelectedItem = originalSource;
        upstreams.Remove(wan);
        targets.SelectedItem = originalTarget;
        choices.Remove(lan);
        outputMode.SelectedIndex = initialMode;
        nav.SelectedIndex = 4;
        window.UpdateLayout();
        var selector = (ComboBox)window.FindName("LanguageSelector");
        var selectedOutput = outputMode.SelectedIndex;
        var quotaPeriod = (ComboBox)window.FindName("ManagementQuotaPeriodCombo");
        var savedPeriod = quotaPeriod.SelectedIndex;
        var beforeIp = editor.Text;
        var localePath = (string)typeof(MainWindow).GetField("_engineSettingsPath", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        foreach (var lang in new[] { "ar", "en" })
        {
            bool rtl = lang == "ar";
            selector.SelectedIndex = rtl ? 1 : 0;
            app.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var pref = System.Text.Json.JsonSerializer.Deserialize<EngineSettings>(File.ReadAllText(localePath));
            if (pref?.InterfaceLanguage != lang || window.FlowDirection != (rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight) ||
                ((ListBoxItem)nav.Items[4]).Content?.ToString() != (rtl ? "قواعد المواقع" : "Website rules") ||
                ((ComboBoxItem)quotaPeriod.Items[0]).Content?.ToString() != (rtl ? "الجلسة" : "Session") ||
                ((ComboBoxItem)quotaPeriod.Items[0]).Tag?.ToString() != "Session" ||
                quotaPeriod.SelectedIndex != savedPeriod || outputMode.SelectedIndex != selectedOutput ||
                editor.Text != beforeIp || editor.FlowDirection != FlowDirection.LeftToRight ||
                ((DataGrid)window.FindName("WebsiteBlockRulesGrid")).Columns[1].Header?.ToString() != (rtl ? "النطاق" : "Domain"))
                throw new InvalidOperationException("Language, layout or preserved values failed: " + lang);
            foreach (var name in TableNames)
            {
                var table = (DataGrid)window.FindName(name);
                if (table.Columns[0].DisplayIndex != (rtl ? table.Columns.Count - 1 : 0))
                    throw new InvalidOperationException("Incorrect column order: " + name);
            }
            foreach (var key in new[] { "WebsiteFiltersToggle", "QuicToggle", "SecureDnsToggle", "LocalDnsToggle", "AdultSitesToggle", "NdpiToggle" })
            {
                var control = (ToggleButton)window.FindName(key);
                var hint = (control.ToolTip as ToolTip)?.Content?.ToString() ?? "";
                if (hint.Length < 35 || hint.Any(c => c >= 'ء' && c <= 'ي') != rtl ||
                    (hint + control.Content).Contains("tiktok", StringComparison.OrdinalIgnoreCase) ||
                    ToolTipService.GetInitialShowDelay(control) < 700)
                    throw new InvalidOperationException("Filter explanation missing: " + key);
            }
        }
        foreach (var key in new[]{"WebsiteBlockRulesGrid","SiteVisitsReportGrid","TopDomainsReportGrid","PolicyList"})
        {
            var domainGrid=(DataGrid)window.FindName(key);
            if (domainGrid.Columns.OfType<DataGridTemplateColumn>().Count(c=>c.CellTemplate.LoadContent() is HotspotManager.Controls.SiteIcon)!=1 ||
                !domainGrid.Columns.Any(c=>c.SortMemberPath=="Domain")) throw new Exception("Expected a separate site icon column in "+key);
        }
        var timeoutBox=(ComboBox)window.FindName("IdleMinutes");
        timeoutBox.ApplyTemplate();
        if (timeoutBox.Template.FindName("PART_EditableTextBox",timeoutBox) is not TextBox timeoutEditor ||
            timeoutEditor.Text!="10") throw new Exception("Idle minutes not displayed: "+timeoutBox.Text);
        timeoutEditor.Text="37";
        if (timeoutBox.Text!="37") throw new Exception("Custom idle minutes not editable");
        timeoutBox.Text="10";
        Console.WriteLine("Language persistence, site icon columns, editable timeout, Arabic layout, menu keys and filter explanations passed");
        var master = (ToggleButton)window.FindName("WebsiteFiltersToggle");
        if (master is CheckBox) throw new InvalidOperationException("Website filter master must be a switch");
        foreach (var option in new[] { "QuicToggle", "SecureDnsToggle", "LocalDnsToggle", "AdultSitesToggle", "NdpiToggle" })
        {
            var setting = (ToggleButton)window.FindName(option);
            setting.ApplyTemplate();
            if (setting.Template.FindName("Track", setting) is not Border)
                throw new InvalidOperationException("Missing switch " + option);
        }
        master.ApplyTemplate();
        if (master.Template.FindName("Track", master) is not Border)
            throw new InvalidOperationException("Missing website filter switch track");
        foreach (var enabled in new[] { false, true })
        {
            master.IsChecked = enabled;
            master.RaiseEvent(new RoutedEventArgs(ToggleButton.ClickEvent));
            var status = ((TextBlock)window.FindName("WebsiteBlockStatusText")).Text;
            if (status.Contains("paused") == enabled) throw new InvalidOperationException("Website toggle status: " + status);
        }
        nav.SelectedIndex = 5;
        window.UpdateLayout();
        var legacy = System.Text.Json.JsonSerializer.Deserialize<EngineSettings>("{}");
        if (Enum.GetValues<NotificationKind>().Any(kind => !legacy.AllowsNotification(kind)))
            throw new InvalidOperationException("Existing installations must keep notifications enabled by default");
        var allNotifications = (ToggleButton)window.FindName("NotificationsToggle");
        var quotaNotifications = (ToggleButton)window.FindName("QuotaNotificationsToggle");
        var connectionNotifications = (ToggleButton)window.FindName("ConnectionNotificationsToggle");
        var updateNotifications = (ToggleButton)window.FindName("UpdateNotificationsToggle");
        var backgroundNotifications = (ToggleButton)window.FindName("BackgroundNotificationsToggle");
        var categoryPanel = (FrameworkElement)window.FindName("NotificationCategories");
        void SetSwitch(ToggleButton control, bool enabled)
        {
            control.IsChecked = enabled;
            control.RaiseEvent(new RoutedEventArgs(ToggleButton.ClickEvent));
        }
        bool Allows(NotificationKind kind) => ((EngineSettings)preferences.GetValue(window)).AllowsNotification(kind);
        void TryToast(NotificationKind kind, string title) => CallRoute("ShowNotification", kind, title, "Test notification");
        bool HasToast(string title) => window.OwnedWindows.Cast<Window>().Any(toast => toast.Title == title);
        var adult = (ToggleButton)window.FindName("AdultSitesToggle");
        var dnsToggle = (ToggleButton)window.FindName("LocalDnsToggle");
        SetSwitch(master, false);
        SetSwitch(adult, true);
        if (master.IsChecked != true || adult.Parent is not WrapPanel panel || panel.Children[panel.Children.Count - 1] != adult)
            throw new InvalidOperationException("Adult filter must be last and enable filtering");
        if (dnsToggle.IsChecked != true || !System.Text.Json.JsonSerializer.Deserialize<EngineSettings>(File.ReadAllText(localePath))!.BlockAdultSites)
            throw new InvalidOperationException("Family DNS must persist and enable Local DNS");
        SetSwitch(dnsToggle, false);
        if (adult.IsChecked == true) throw new InvalidOperationException("Family DNS requires Local DNS");
        var websiteTable = (DataGrid)window.FindName("WebsiteBlockRulesGrid");
        var originalRows = websiteTable.ItemsSource;
        var siteRows = new List<MainWindow.WebsiteBlockRuleDisplayRow> {
            new() { Domain = "one.example", IsEnabled = true }, new() { Domain = "other.test" }
        };
        websiteTable.ItemsSource = siteRows;
        var searchSites = (TextBox)window.FindName("WebsiteSearchBox");
        searchSites.Text = " OTH ";
        if (websiteTable.Items.Count != 1 || websiteTable.Items[0] != siteRows[1] || !siteRows[0].IsEnabled)
            throw new InvalidOperationException("Partial search must leave rules intact");
        ((Button)window.FindName("ClearWebsiteSearch")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (websiteTable.Items.Count != 2) throw new InvalidOperationException("Clear website search");
        websiteTable.ItemsSource = originalRows;
        Console.WriteLine("Family filter controls and domain search passed");
        SetSwitch(quotaNotifications, false);
        TryToast(NotificationKind.Quota, "Quota test");
        TryToast(NotificationKind.DeviceConnection, "Connection test");
        if (Allows(NotificationKind.Quota) || !Allows(NotificationKind.DeviceConnection) ||
            HasToast("Quota test") || !HasToast("Connection test"))
            throw new InvalidOperationException("Notification categories must operate independently");
        SetSwitch(allNotifications, false);
        if (categoryPanel.IsEnabled || Enum.GetValues<NotificationKind>().Any(Allows) || HasToast("Connection test"))
            throw new InvalidOperationException("Master must mute all categories and dismiss visible toasts");
        TryToast(NotificationKind.DeviceConnection, "Muted connection test");
        TryToast(NotificationKind.SoftwareUpdate, "Muted update test");
        if (HasToast("Muted connection test") || HasToast("Muted update test"))
            throw new InvalidOperationException("Master mute must suppress new notifications");
        ReloadRoute();
        if (allNotifications.IsChecked != false || quotaNotifications.IsChecked != false ||
            connectionNotifications.IsChecked != true || categoryPanel.IsEnabled)
            throw new InvalidOperationException("Notification settings did not survive reload");
        SetSwitch(allNotifications, true);
        if (!categoryPanel.IsEnabled || Allows(NotificationKind.Quota) || !Allows(NotificationKind.DeviceConnection))
            throw new InvalidOperationException("Master unmute must preserve individual preferences");
        SetSwitch(updateNotifications, false);
        SetSwitch(backgroundNotifications, false);
        if (Allows(NotificationKind.SoftwareUpdate) || Allows(NotificationKind.Background))
            throw new InvalidOperationException("Optional notification types must be individually mutable");
        SetSwitch(quotaNotifications, true);
        SetSwitch(updateNotifications, true);
        SetSwitch(backgroundNotifications, true);
        Console.WriteLine("Notification controls, filtering, and persistence passed");
        window.WindowState = WindowState.Normal;
        CheckTables(window);
        var sortProbe = new DataGrid { AutoGenerateColumns = false };
        var sortColumn = new DataGridTextColumn { SortMemberPath = "DeviceType" };
        sortProbe.Columns.Add(sortColumn);
        sortProbe.ItemsSource = new[] { new DeviceRow { DeviceType = "Start" } };
        foreach (var direction in new[] { System.ComponentModel.ListSortDirection.Descending, System.ComponentModel.ListSortDirection.Ascending })
        {
            sortProbe.Items.SortDescriptions.Clear();
            sortProbe.Items.SortDescriptions.Add(new("DeviceType", direction));
            sortColumn.SortDirection = direction;
            for (int refresh = 0; refresh < 3; refresh++)
            {
                TableRows.Replace(sortProbe, new[] { new DeviceRow { DeviceType = "B" }, new DeviceRow { DeviceType = "A" }, new DeviceRow { DeviceType = "C" } });
                if (sortColumn.SortDirection != direction || ((DeviceRow)sortProbe.Items[0]).DeviceType !=
                    (direction == System.ComponentModel.ListSortDirection.Ascending ? "A" : "C"))
                    throw new Exception("Table refresh lost the sort order");
            }
        }
        Console.WriteLine("Ascending and descending table refresh passed");
        if (((SolidColorBrush)app.Resources["ResetBrush"]).Color.ToString() != "#FFFA932C")
            throw new Exception("Incorrect reset color");
        var rulesTable = (DataGrid)window.FindName("WebsiteBlockRulesGrid");
        foreach (var id in new[] { "AllDevicesGrid", "HomeConnectedDevicesGrid" })
        {
            var grid = (DataGrid)window.FindName(id);
            if (grid.FontSize is < 10.5 or > 15 || grid.FontWeight != rulesTable.FontWeight)
                throw new Exception("Device table typography " + id);
            var quotaColumn = grid.Columns.OfType<DataGridTemplateColumn>().Single(c => c.SortMemberPath == "QuotaPercent");
            var probe = new ContentPresenter { ContentTemplate = quotaColumn.CellTemplate };
            foreach (int? percent in new int?[] { null, 0, 49, 50, 79, 80, 100 })
            {
                probe.Content = new DeviceRow { QuotaPercent = percent, MonthlyUsageText = "713 MB" };
                probe.Measure(new Size(160, 48));
                probe.Arrange(new Rect(0, 0, 160, 48));
                probe.UpdateLayout();
                var bar = FindVisual<ProgressBar>(probe);
                var caption = FindVisual<TextBlock>(probe);
                if (bar == null || caption?.Text != (percent.HasValue ? percent + "%" : "∞  713 MB") ||
                    bar.Visibility != Visibility.Visible ||
                    bar.Value != (percent ?? 0)) throw new Exception("Quota meter value " + percent);
                var indicator = (FrameworkElement)bar.Template.FindName("PART_Indicator", bar);
                if (bar.ActualHeight < 28 || caption.VerticalAlignment != VerticalAlignment.Center ||
                    Math.Abs(caption.TranslatePoint(new System.Windows.Point(caption.ActualWidth/2,caption.ActualHeight/2),bar).Y - bar.ActualHeight/2) > 1 ||
                    indicator.Opacity != 1 || Math.Abs(indicator.ActualWidth - bar.ActualWidth * (percent ?? 0) / 100) > 1 ||
                    percent.HasValue && ((SolidColorBrush)bar.Foreground).Color.ToString() != (percent >= 80 ? "#FFAE445A" : percent >= 50 ? "#FFAC550D" : "#FF176648"))
                    throw new Exception("Quota meter fill " + percent);
            }
        }
        QuotaPreview.Render(window);
        Console.WriteLine("Quota bar labels, widths, thresholds and device typography passed");
        int rendered = 0;
        var themeNames = new[] { "mint", "blue", "dark", "redwood" };
        foreach (int theme in new[] { 1, 2, 3, 0 })
        {
            themes.SelectedIndex = theme;
            var saved = System.Text.Json.JsonSerializer.Deserialize<EngineSettings>(File.ReadAllText(localePath));
            var rail = (Border)window.FindName("NavigationRail");
            if (saved.InterfaceTheme != themeNames[theme] || (rail.Margin == new Thickness(0)) != (theme == 3) ||
                ((SolidColorBrush)rail.Background).Color.ToString() != new[] { "#FFF6F4E8", "#FFF8FAFC", "#FF1A1A1A", "#FF312D2A" }[theme])
                throw new InvalidOperationException("Theme not applied and saved: " + themeNames[theme]);
            foreach (var (language, width, height) in new[] { (1, 1366, 768), (1, 1000, 620), (0, 1366, 768), (0, 1000, 620) })
            {
                selector.SelectedIndex = language;
                app.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                window.Width = width;
                window.Height = height;
                for (int i = 0; i < pages.Length; i++)
                {
                    nav.SelectedIndex = i;
                    window.UpdateLayout();
                    var view = (Grid)window.FindName(pages[i] + "ContentGrid");
                    var brandTitle = (TextBlock)window.FindName("BrandTitle");
                    var icon = (Border)window.FindName("BrandIcon");
                    if (string.IsNullOrEmpty(((TextBlock)window.FindName("TransferBadge")).Text) &&
                        Math.Abs(brandTitle.TranslatePoint(new Point(0,brandTitle.ActualHeight/2),icon).Y-icon.ActualHeight/2)>1)
                        throw new InvalidOperationException("Brand title is not centered");
                    var exitButton = (Button)window.FindName("ExitButton");
                    var usagePanel = (Border)window.FindName("MonthlyUsagePanel");
                    double Center(FrameworkElement element) => element.TranslatePoint(new Point(element.ActualWidth/2,0),window).X;
                    if (window.FindName("RoutingDot") != null || badge.ActualHeight!=exitButton.ActualHeight ||
                        badge.ActualHeight!=usagePanel.ActualHeight || (Center(exitButton)-Center(badge))*(Center(usagePanel)-Center(badge))>=0)
                        throw new InvalidOperationException("Header order or size");
                    if (!badge.IsVisible || badge.ActualWidth < 40) throw new InvalidOperationException("Missing routing indicator");
                    if (!view.IsVisible || view.ActualWidth < 600 || view.ActualHeight < 350)
                        throw new InvalidOperationException(pages[i] + " has no usable layout");
                    if (pages[i] == "Reports")
                    {
                        var filterPanel = (Border)window.FindName("ReportFilterPanel");
                        var toggleFilters = (Button)window.FindName("ReportFilterButton");
                        if (filterPanel.IsVisible) throw new Exception("Filters should start collapsed");
                        toggleFilters.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        window.UpdateLayout();
                        if (!filterPanel.IsVisible) throw new Exception("Could not expand filters");
                        if (Math.Abs(((Button)window.FindName("DeleteHistoryButton")).ActualHeight -
                            ((Button)window.FindName("LastMonthButton")).ActualHeight) > 0.5)
                            throw new Exception("Report action heights differ");
                        foreach (var key in new[]{"ReportFromDatePicker","ReportToDatePicker"})
                        {
                            var reportDateControl=(DatePicker)window.FindName(key);
                            reportDateControl.ApplyTemplate();
                            if (reportDateControl.Template.FindName("PART_Button",reportDateControl) is not Button { Content: System.Windows.Shapes.Path })
                                throw new Exception("Missing calendar glyph " + key);
                        }
                        var queryBox=(TextBox)window.FindName("ReportSearchBox");
                        queryBox.Text="example";
                        toggleFilters.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if (filterPanel.IsVisible || queryBox.Text!="example" || ((TextBlock)window.FindName("FilterCount")).Text=="")
                            throw new Exception("Collapsed filters lost query or indicator");
                        queryBox.Clear();
                        window.UpdateLayout();
                    }
                    if (pages[i] == "WebsiteBlocking")
                    {
                        var policyTabs = (TabControl)window.FindName("PolicyTabs");
                        if (policyTabs.Items.Count != 3) throw new Exception("Expected three rule scopes");
                        foreach (int index in new[] {1,2,0})
                        {
                            policyTabs.SelectedIndex = index;
                            window.UpdateLayout();
                            if (((FrameworkElement)window.FindName("GlobalRules")).IsVisible != (index == 0) ||
                                ((FrameworkElement)window.FindName("PolicyDomain")).IsVisible != (index == 1) ||
                                ((FrameworkElement)window.FindName("DeviceGroups")).IsVisible != (index == 2) ||
                                ((FrameworkElement)window.FindName("AllDays")).IsVisible != (index == 1))
                                throw new Exception("Incorrect policy tab " + index);
                        }
                    }
                    if (pages[i] == "Devices")
                    {
                        var deviceTabs = (TabControl)window.FindName("DeviceTabs");
                        foreach (int tab in new[] { 0, 3, 2, 1 })
                        {
                            deviceTabs.SelectedIndex = tab;
                            window.UpdateLayout();
                            if (((ContentControl)window.FindName("GroupHost")).IsVisible != (tab == 3) ||
                                ((DataGrid)window.FindName("AllDevicesGrid")).IsVisible == (tab == 3))
                                throw new Exception("Group editor must occupy its own tab");
                            if (tab==3)
                            {
                                var host=(ContentControl)window.FindName("GroupHost");
                                var draft=(GroupsEditor)host.Content;
                                foreach(var key in new[]{"Groups","GroupName","Profiles","Quota","Day","Extra","AfterDown",
                                    "AfterUp","Members","ProfileList","ProfileName","DownRate","UpRate"})
                                {
                                    var control=(FrameworkElement)draft.FindName(key);
                                    if(System.Windows.Automation.AutomationProperties.GetLabeledBy(control) is not TextBlock label ||
                                       string.IsNullOrWhiteSpace(label.Text))throw new Exception("Missing group label "+key);
                                }
                                var titleBox=(TextBox)draft.FindName("GroupName");
                                var originalTitle=titleBox.Text;
                                titleBox.Text="Pending";
                                deviceTabs.SelectedIndex=0;
                                if (host.Content!=null) throw new Exception("Group timer view remained attached");
                                deviceTabs.SelectedIndex=3;
                                if (host.Content!=draft || titleBox.Text!="Pending") throw new Exception("Device tab lost draft");
                                nav.SelectedIndex=0;
                                nav.SelectedIndex=2;
                                if (host.Content!=draft || titleBox.Text!="Pending") throw new Exception("Main tab lost draft");
                                titleBox.Text=originalTitle;
                                window.UpdateLayout();
                            }
                            foreach (string action in new[] { "ResetDeviceTotalsButton", "ResetMonthlyUsageButton" })
                                if (((Button)window.FindName(action)).IsVisible != (tab == 1))
                                    throw new Exception("Reset action outside quota: " + action);
                            if (((FrameworkElement)window.FindName("DeviceAdminActions")).IsVisible != (tab == 0) ||
                                ((FrameworkElement)window.FindName("QuotaControls")).IsVisible != (tab == 1) ||
                                ((FrameworkElement)window.FindName("BandwidthControls")).IsVisible != (tab == 2))
                                throw new Exception("Incorrect devices page " + tab);
                            CheckVisibleTableWidths(window);
                        }
                        foreach (var name in new[] { "ManagementDeviceQuotaUnitCombo", "ManagementQuotaPeriodCombo" })
                        {
                            var combo = (ComboBox)window.FindName(name);
                            combo.ApplyTemplate();
                            var toggle = (System.Windows.Controls.Primitives.ToggleButton)combo.Template.FindName("DropDownToggle", combo);
                            toggle.ApplyTemplate();
                            var arrow = (Border)toggle.Template.FindName("ArrowButtonBorder", toggle);
                            if (toggle.ActualWidth < combo.ActualWidth - 5 || !arrow.IsHitTestVisible)
                                throw new InvalidOperationException(name + " must open across its full width");
                            if (arrow.CornerRadius.TopRight <= 0 || arrow.CornerRadius.BottomRight <= 0)
                                throw new InvalidOperationException(name + " square arrow edge");
                        }
                    }
                    if (pages[i] == "Devices") ((TabControl)window.FindName("DeviceTabs")).SelectedIndex = 0;
                    if (pages[i] is "Reports" or "About")
                    {
                        var tabs = (TabControl)window.FindName(pages[i] + "Tabs");
                        for (int tab = 0; tab < tabs.Items.Count; tab++)
                        {
                            tabs.SelectedIndex = tab;
                            window.UpdateLayout();
                            if (pages[i] == "Reports")
                            {
                                var item = (TabItem)tabs.Items[tab];
                                var line = (Border)item.Template.FindName("Line", item);
                                if (line.BorderThickness.Bottom <= 0 ||
                                    ((SolidColorBrush)line.Background).Color != ThemeService.Brush("PanelBrush").Color ||
                                    tabs.Items.Cast<TabItem>().Any(t => Math.Abs(t.ActualWidth - item.ActualWidth) > 1.1))
                                    throw new Exception("Uneven or shaded report headers");
                            }
                            if (pages[i] == "About")
                            {
                                string[] fields = tab switch { 0 => ["AboutTitle"], 2 => ["WebPasswordHint"], 3 => ["PrivacyBody", "CreditsBody"], _ => [] };
                                foreach (var name in fields)
                                {
                                    var text = (TextBlock)window.FindName(name);
                                    if (!text.IsVisible || string.IsNullOrWhiteSpace(text.Text) ||
                                        ((SolidColorBrush)text.Foreground).Color == ThemeService.Brush("PanelBrush").Color)
                                        throw new InvalidOperationException("Unreadable About text: " + name);
                                }
                            }
                            CheckVisibleTableWidths(window);
                        }
                        tabs.SelectedIndex = 0;
                    }
                    CheckVisibleTableWidths(window);
                    var frame = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                    frame.Render((Visual)window.Content);
                    rendered++;
                    Console.WriteLine($"{themeNames[theme]} {UiLanguage.Current.Direction} {width} {pages[i]} rendered");
                }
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
        var quotaSample = new DeviceTrafficSnapshot { QuotaEnabled = true, QuotaBytes = 1000 };
        var quotaDevice = new DeviceRow();
        foreach (var (used, expected, band) in new[] { (499, 49, "Low"), (500, 50, "Medium"), (800, 80, "High"), (1001, 100, "High") })
        {
            quotaSample.QuotaUsedBytes = used;
            quotaDevice.UpdateFrom(new DeviceRow { QuotaPercent = quotaSample.QuotaPercent });
            if (quotaDevice.QuotaPercent != expected || quotaDevice.QuotaBand != band) throw new Exception("Quota display boundary");
        }
        quotaSample.QuotaEnabled = false;
        if (quotaSample.QuotaPercent != null) throw new Exception("Disabled quota should not display a percentage");
        Scan(1);
        var first = (DeviceRow)devices.Items[0];
        if (first.DeviceType != "Ahmed" || !((DeviceRow)devices.Items[2]).IsUnknown)
            throw new InvalidOperationException("Expected alphabetical names followed by unknown clients");
        devices.SelectedItem = first;
        string EditorTag(string name) => (string)((ComboBoxItem)((ComboBox)window.FindName(name)).SelectedItem).Tag;
        if (EditorTag("ManagementDeviceQuotaUnitCombo")!="GB" || EditorTag("ManagementQuotaPeriodCombo")!="Monthly")
            throw new Exception("New device must start in GB / Monthly");
        int changes = 0;
        rows.CollectionChanged += (_, _) => changes++;
        Scan(2);
        if (changes != 0 || devices.SelectedItem != first || first.MonthlyBytes != 2)
            throw new InvalidOperationException("Updating usage should preserve selection and row identity");
        deviceView.SortDescriptions.Clear();
        deviceView.SortDescriptions.Add(new(nameof(DeviceRow.MacAddress), System.ComponentModel.ListSortDirection.Ascending));
        Scan(3);
        if (((DeviceRow)devices.Items[0]).DeviceType != "Zed" || !((DeviceRow)devices.Items[2]).IsUnknown)
            throw new InvalidOperationException("Manual sort inside named and unknown sections");
        if (!window.ShowUnknownDevices || deviceView.Groups.Count!=2)
            throw new Exception("Unknown group default");
        window.UpdateLayout();
        Button FindUnknown(DependencyObject parent)
        {
            if (parent is Button { Name: "UnknownHeader", IsVisible: true } result) return result;
            for (int i=0; i<VisualTreeHelper.GetChildrenCount(parent); i++)
                if (FindUnknown(VisualTreeHelper.GetChild(parent,i)) is Button found) return found;
            return null;
        }
        var unknownHeader = FindUnknown(devices) ?? throw new Exception("Missing unknown device header");
        var section = (GroupItem)unknownHeader.TemplatedParent;
        var members = (ItemsPresenter)section.Template.FindName("SectionRows",section);
        unknownHeader.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();
        if (members.Visibility!=Visibility.Collapsed) throw new Exception("Unknown rows still shown");
        ReloadRoute();
        if (window.ShowUnknownDevices || rows.Count!=3) throw new Exception("Unknown collapse persistence");
        CallRoute("ToggleUnknown_Click",window,new RoutedEventArgs());
        ReloadRoute();
        if (!window.ShowUnknownDevices) throw new Exception("Unknown expand persistence");
        Console.WriteLine("Unknown device grouping and preferences passed");
        Console.WriteLine("Device ordering and in-place updates passed");
        nav.SelectedIndex = 4;
        ((TabControl)window.FindName("PolicyTabs")).SelectedIndex = 2;
        var picker = (ComboBox)window.FindName("DevicePicker");
        var addTool = (InlineTool)window.FindName("AddDeviceTool");
        var searchTool = (InlineTool)window.FindName("GroupSearchTool");
        var groupSearch = (TextBox)window.FindName("GroupSearch");
        if (picker.Visibility != Visibility.Collapsed || groupSearch.Visibility != Visibility.Visible || searchTool.IsChecked != true)
            throw new Exception("Only search should be open by default");
        var homeSearch=(InlineTool)window.FindName("HomeTool");
        if (homeSearch.IsChecked!=true) throw new Exception("Overview search not open");
        homeSearch.SetOpen(false);
        if (((TextBox)window.FindName("HomeDeviceSearch")).Visibility!=Visibility.Collapsed) throw new Exception("Overview search not collapsible");
        var sharedRow=new DeviceRow();
        var pool=new DeviceGroup(Guid.NewGuid(),"Shared",[],null,true,200,1,Used:120);
        MainWindow.SetOverviewQuota(sharedRow,null,pool);
        if (!sharedRow.UsesGroupQuota || sharedRow.QuotaPercent!=60) throw new Exception("Shared overview quota");
        MainWindow.SetOverviewQuota(sharedRow,30,pool);
        if (sharedRow.UsesGroupQuota || sharedRow.QuotaPercent!=30) throw new Exception("Device quota priority");
        searchTool.SetOpen(true, false);
        groupSearch.Text = "no-such-device";
        if (groupSearch.Visibility != Visibility.Visible || picker.Visibility != Visibility.Collapsed)
            throw new Exception("Searching should not open the add picker");
        addTool.SetOpen(true, false);
        window.UpdateLayout();
        if (groupSearch.Visibility != Visibility.Collapsed || groupSearch.Text != "" || !picker.IsVisible)
            throw new Exception("Opening the add picker left a hidden filter");
        picker.ApplyTemplate();
        var findDevice = (TextBox)picker.Template.FindName("PART_EditableTextBox",picker);
        if (picker.Template.FindName("PickerHint",picker) is not TextBlock { Visibility: Visibility.Visible } pickerWatermark ||
            string.IsNullOrWhiteSpace(pickerWatermark.Text)) throw new Exception("Device picker hint missing");
        if (!picker.IsEditable || findDevice.Visibility!=Visibility.Visible) throw new Exception("Inline device search unavailable");
        if (picker.Items[0] != first || !((DeviceRow)picker.Items[2]).IsUnknown)
            throw new Exception("Device picker must sort named clients first");
        HotspotManager.Services.DevicePickerBehavior.Open(picker,findDevice);
        if(!picker.IsDropDownOpen) throw new Exception("Device picker did not open for editing");
        findDevice.Text = "ahM";
        if (pickerWatermark.Visibility != Visibility.Collapsed) throw new Exception("Hint covers device input");
        if (picker.Items.Count != 1 || picker.Items[0] != first) throw new Exception($"Device search: {picker.Items.Count} results for {findDevice.Text}, selection {picker.SelectedIndex}");
        picker.IsDropDownOpen=false;
        picker.SelectedItem = first;
        var groups = (DataGrid)window.FindName("DeviceGroupList");
        var policyGrid = (DataGrid)window.FindName("PolicyList");
        void ClickRow(DataGrid grid, object row, int buttonIndex)
        {
            var actions = grid.Columns.OfType<DataGridTemplateColumn>().Last();
            var buttons = (WrapPanel)actions.CellTemplate.LoadContent();
            buttons.DataContext = row;
            ((Button)buttons.Children[buttonIndex]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        object DeviceGroup() => groups.Items.Cast<object>().Single(r =>
            (string)r.GetType().GetProperty("Mac").GetValue(r) == first.MacAddress);
        ClickRow(groups, DeviceGroup(), 1);
        if (groups.IsVisible || !((FrameworkElement)window.FindName("DeviceRuleHeading")).IsVisible)
            throw new Exception("Expected a separate device editor");
        ((TextBox)window.FindName("PolicyDomain")).Text = "device-policy.example";
        ((Button)window.FindName("SaveSiteRuleButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        object DeviceSite() => policyGrid.Items.Cast<object>().Single(r =>
            (string)r.GetType().GetProperty("Domain").GetValue(r) == "device-policy.example");
        bool DisabledSite() => (bool)DeviceSite().GetType().GetProperty("Inactive").GetValue(DeviceSite());
        var ruleDb = (DatabaseService)typeof(MainWindow).GetField("_database", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        var fullId = ruleDb.AddWebsiteBlockRule("device-policy.example");
        CallRoute("ShowPolicies");
        string RuleField(string field) => (string)DeviceSite().GetType().GetProperty(field).GetValue(DeviceSite());
        if (RuleField("FullBlock") != "Full blocking" || RuleField("Status") != "Blocked")
            throw new Exception("Missing full membership or incorrect rule status while offline");
        ClickRow(policyGrid, DeviceSite(), 1);
        if (!DisabledSite() || RuleField("Status") != "Disabled" || RuleField("FullBlock") != "Full blocking" ||
            !ruleDb.GetWebsiteBlockRules().Single(r => r.Id == fullId).IsEnabled)
            throw new Exception("Device rule toggle must not affect the full block");
        ruleDb.DeleteWebsiteBlockRule(fullId);
        var backToDevices=(Button)window.FindName("BackToDevicesButton");
        if(backToDevices.Content is not System.Windows.Shapes.Path backGlyph || backGlyph.Stroke!=window.FindResource("NegativeBrush") ||
            string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(backToDevices)))
            throw new Exception("Device editor back arrow must be red and accessible");
        backToDevices.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!groups.IsVisible) throw new Exception("Back arrow must reopen devices");
        var scopes = (TabControl)window.FindName("PolicyTabs");
        scopes.SelectedIndex = 0;
        scopes.SelectedIndex = 2;
        ClickRow(groups, DeviceGroup(), 0);
        ClickRow(groups, DeviceGroup(), 0);
        ClickRow(groups, DeviceGroup(), 1);
        if (!DisabledSite()) throw new Exception("Resuming device rules lost an individual preference");
        ClickRow(policyGrid, DeviceSite(), 2);
        scopes.SelectedIndex = 0;
        nav.SelectedIndex = 2;
        nav.SelectedIndex = 4;
        scopes.SelectedIndex = 1;
        var scheduleHint = (TextBlock)window.FindName("ScheduleHint");
        var everyClient = (CheckBox)window.FindName("EveryClient");
        if (scheduleHint.Parent != everyClient.Parent || Grid.GetColumn(scheduleHint) != 1 ||
            string.IsNullOrWhiteSpace(scheduleHint.Text) || scheduleHint.TextWrapping != TextWrapping.Wrap)
            throw new Exception("Schedule guidance must wrap beside All devices");
        if (((TextBox)window.FindName("KeepDays")).TextAlignment != TextAlignment.Center)
            throw new Exception("History retention value must be centered");
        var allDays = (CheckBox)window.FindName("AllDays");
        var days = ((WrapPanel)window.FindName("PolicyDays")).Children.Cast<CheckBox>().ToArray();
        foreach (bool select in new[] { false, true })
        {
            allDays.IsChecked = select;
            allDays.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if (days.Length != 7 || days.Any(d => d.IsChecked != select)) throw new Exception("All days selection");
        }
        days[0].IsChecked = false;
        days[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        if (allDays.IsChecked != false) throw new Exception("Day selection sync");
        scopes.SelectedIndex = 0;
        nav.SelectedIndex = 2;
        Console.WriteLine("Device selection, scoped editor, group resume and rule actions passed");
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var state = typeof(MainWindow).GetField("_quotaState", flags).GetValue(window);
        T Read<T>(string key) => (T)state.GetType().GetProperty(key).GetValue(state);
        var engine = (TrafficEngine)typeof(MainWindow).GetField("_trafficEngine", flags).GetValue(window);
        var db = (DatabaseService)typeof(MainWindow).GetField("_database", flags).GetValue(window);
        var calendar = Read<DeviceCalendarUsage>("Calendar");
        var restoreMonth = typeof(MainWindow).GetMethod("ReconcileMonthlyUsage", flags);
        var monthStart = DeviceCalendarUsage.MonthStart(DateTime.Today);
        db.RecordUsageSample(first.MacAddress, 999999, 1, monthStart.AddSeconds(-1).ToUniversalTime());
        db.RecordUsageSample(first.MacAddress, 400, 347, DateTime.UtcNow);
        Read<Dictionary<string, string>>("DeviceQuotaPeriods")[first.MacAddress] = "Monthly";
        Read<Dictionary<string, string>>("DeviceQuotaPeriodKeys")[first.MacAddress] =
            monthStart.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        engine.SetDeviceQuota(first.MacAddress, 1000, true);
        restoreMonth.Invoke(window, [false]);
        restoreMonth.Invoke(window, [false]);
        typeof(MainWindow).GetMethod("UpdateDeviceRowsFromEngine", flags).Invoke(window, null);
        if (first.IsOnline || first.QuotaPercent != 74 || first.MonthlyBytes != 747 || Read<long>("MonthlyUsedBytes") != 747)
            throw new Exception("Offline monthly recovery, month boundary or duplicate counting");
        Console.WriteLine("Offline quota and monthly summary recovery passed");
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
        restoreMonth.Invoke(window, [false]);
        if (!db.HasMonthlyReset(monthStart) || Read<long>("MonthlyUsedBytes") != 0)
            throw new Exception("Automatic recovery undid the manual monthly reset");
        if (calendar.Monthly.Count != 0 || rows.Any(row => row.MonthlyBytes != 0 || row.QuotaExceeded ||
            row.InternetEnabled != (row == first)) || Read<Dictionary<string, long>>("DeviceQuotaPeriodUsedBytes").Values.Any(v => v != 0))
            throw new InvalidOperationException("Monthly reset must refresh all clients and preserve approvals");
        Console.WriteLine("Monthly device reset passed");
        ((TabControl)window.FindName("DeviceTabs")).SelectedIndex = 1;
        devices.ItemsSource = new[] { new HotspotManager.Models.DeviceRow { QuotaText = "50 GB / Monthly", DeviceType = "Test client", IpAddress = "192.168.137.2",
            MacAddress = "02:00:00:00:00:01", IsOnline = false } };
        window.UpdateLayout();

        CheckVisibleTableWidths(window);
        var big = window.Width = 1500;
        CheckVisibleTableWidths(window);
        var largeFont = devices.FontSize;
        window.Width = 1000;
        CheckVisibleTableWidths(window);
        if (devices.IsVisible && devices.FontSize >= largeFont)
            throw new InvalidOperationException("Table font did not shrink");
        foreach (var column in devices.Columns.Where(c => c.SortMemberPath is "IsOnline" or "QuotaText"))
        {
            var content = column.GetCellContent(devices.Items[0]);
            var label = content == null ? null : FindVisual<TextBlock>(content);
            if (label == null || label.TextWrapping != TextWrapping.NoWrap || label.ActualWidth <= 0)
                throw new Exception("Missing single-line cell " + column.SortMemberPath);
            Console.WriteLine($"Single-line {label.Text} at {label.FontSize} in {label.ActualWidth}");
        }
        window.Width = big;
        ((TabControl)window.FindName("DeviceTabs")).SelectedIndex = 0;

        Console.WriteLine($"{rendered} WPF view checks passed");
        const string clientA = "02:00:00:00:10:01", clientB = "02:00:00:00:10:02";
        var entry = new MainWindow.BackupEntry(clientA, "Phone", "Test", "192.168.1.9", "Unknown", "", 3,
            true, 2.5, 1, 50, "MB", "Monthly", 12345, 50, 120, 12345, 12000, 345);
        var backup = new MainWindow.DeviceBackup(1, DateTime.Today, [entry]);
        var json = System.Text.Json.JsonSerializer.Serialize(backup);
        db.EnsureHistoricalDevice(clientB);
        window.RestoreDeviceBackup(MainWindow.ReadDeviceBackup(json));
        window.RestoreDeviceBackup(MainWindow.ReadDeviceBackup(json));
        var importedState = typeof(MainWindow).GetField("_quotaState", flags).GetValue(window);
        if ((long)importedState.GetType().GetProperty("MonthlyUsedBytes").GetValue(importedState) != entry.Monthly)
            throw new Exception("Imported usage must update the monthly header exactly once");
        var exported = window.CreateDeviceBackup().Devices;
        if (!exported.Contains(entry) || !exported.Any(d => d.Mac == clientB))
            throw new InvalidOperationException("Device policy round-trip or merge failed");
        db.Initialize();
        var visitTime = DateTime.UtcNow;
        db.RecordSiteVisit(clientA, "one.example", visitTime, ipAddress:"192.0.2.44");
        db.RecordSiteVisit(clientA, "one.example", visitTime.AddSeconds(1), "TLS / SNI", "Filter applied");
        db.RecordSiteVisit(clientA, "one.example", visitTime.AddSeconds(2), "Local DNS refusal", "Blocked");
        db.RecordSiteVisit(clientA, "one.example", visitTime.AddSeconds(3), "DNS", "Rule match");
        var attempt = db.GetSiteVisitReports().Single(r => r.MacAddress == clientA);
        if(!db.RecordedIconHosts(["one.example","missing.example"]).SequenceEqual(new[]{"one.example"}))throw new Exception("Icon history scope");
        if (attempt.IpAddress!="192.0.2.44" || attempt.Outcome != "Blocked" || attempt.DetectionMethod != "Local DNS refusal")
            throw new InvalidOperationException("Lost refusal during visit merge");
        Console.WriteLine("Routing indicator and blocked visit merge passed");
        db.RecordSiteVisit(clientB, "two.example", visitTime.AddMilliseconds(10));
        var chronological = db.GetSiteVisitReports();
        if(chronological[0].Domain!="two.example" || chronological[1].Outcome!="Blocked")
            throw new Exception("Older blocked request pinned above newer request");
        var requestGrid=(DataGrid)window.FindName("SiteVisitsReportGrid");
        HotspotManager.Controls.TableRows.Replace(requestGrid,chronological.AsEnumerable().Reverse().ToList());
        requestGrid.Items.SortDescriptions.Clear();
        requestGrid.Items.SortDescriptions.Add(new("Outcome",System.ComponentModel.ListSortDirection.Ascending));
        MainWindow.NewestRequestsFirst(requestGrid);
        if (((SiteVisitReportRow)requestGrid.Items[0]).Domain!="two.example" ||
            requestGrid.Items.SortDescriptions[0].PropertyName!="RequestedUtc")
            throw new Exception("Site request time ordering did not replace status sort");
        Console.WriteLine("Site requests newest first, independent of outcome and display precision");
        var date = visitTime.ToLocalTime().Date;
        if (db.GetSiteVisitReports(1, date.AddDays(-1), date.AddDays(1), clientA).Single().MacAddress != clientA ||
            db.GetSiteVisitReports(1, date.AddDays(-3), date.AddDays(-2), clientA).Count != 0)
            throw new InvalidOperationException("Report filters must precede row limits");
        if (db.RequestedDomains(date.AddDays(-1),date.AddDays(1),clientA,true).Count!=1 ||
            db.GetSiteVisitReports(1,date.AddDays(-1),date.AddDays(1),clientB,true).Count!=0)
            throw new Exception("Blocked report scope");
        if (db.ClearSiteVisits(clientA) != 1 || !db.GetSiteVisitReports().Any(v => v.MacAddress == clientB))
            throw new InvalidOperationException("Per-device visit deletion failed");
        db.ClearSiteVisits(null);
        if (db.GetSiteVisitReports().Count != 0 || !window.CreateDeviceBackup().Devices.Contains(entry))
            throw new InvalidOperationException("Clearing visits must preserve devices");
        Console.WriteLine("Device backups, quota merge and visit deletion passed");
        DeviceTransferChecks.Run(window,entry);
        DeviceSyncChecks.Run(window,entry);
        const string notes="RoutePilot 1.0.48\n- Windows x64 installer: Setup.exe\n## العربية\n- تحسين\n## English\n- Faster";
        if(MainWindow.CompactNotes(notes,false)!="• Faster" || MainWindow.CompactNotes(notes,true)!="• تحسين" ||
           MainWindow.CompactNotes("RoutePilot 1.0.48",false)!="") throw new Exception("Update summary duplication");
        var notice=(Button)window.FindName("PendingUpdateNotice");
        var aboutTabs=(TabControl)window.FindName("AboutTabs");
        aboutTabs.SelectedIndex=1;
        var exampleUrl=new Uri("https://example.invalid/fixture");
        CallRoute("ShowVerifiedUpdate",new GitHubUpdateService.ReleaseInfo(new Version(9,0,0),"v9.0.0","Test","",exampleUrl,exampleUrl,new string('a',64),1048576),"fixture");
        notice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();
        if (nav.SelectedIndex!=5 || aboutTabs.SelectedIndex!=0 || notice.Visibility!=Visibility.Visible ||
            ((Button)window.FindName("InstallUpdateButton")).Visibility!=Visibility.Visible ||
            !((TextBlock)window.FindName("TransferReadout")).Text.Contains("1 MB"))
            throw new InvalidOperationException("Pending update notice navigation or readout");
        var noticeRail=(Border)window.FindName("NavigationRail");
        var noticeCenter=notice.TranslatePoint(new Point(notice.ActualWidth/2,0),noticeRail).X;
        if (Math.Abs(noticeCenter-noticeRail.ActualWidth/2)>1.5) throw new Exception("Unbalanced update notice");
        CallRoute("ClearPending");
        if(notice.Visibility!=Visibility.Collapsed) throw new Exception("Pending notice did not clear");
        Console.WriteLine("Pending notice and update card navigation passed");
        MeterChecks.Run(window);
        var tray = typeof(MainWindow).GetField("_trayIcon", hidden)?.GetValue(window) as System.Windows.Forms.NotifyIcon;
        var trayMenu = tray?.ContextMenuStrip;
        bool closed = false;
        bool exited = false;
        window.Closed += (_, _) => closed = true;
        app.Exit += (_, _) => exited = true;
        ((Button)window.FindName("ExitButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!window.IsEnabled || ((FrameworkElement)window.FindName("AppContent")).IsHitTestVisible ||
            ((FrameworkElement)window.FindName("InstallOverlay")).Visibility!=Visibility.Visible ||
            string.IsNullOrWhiteSpace(((TextBlock)window.FindName("InstallStage")).Text))
            throw new InvalidOperationException("Exit must show progress without disabling the window theme");
        // Exit is an async command; let the dispatcher finish any pending shutdown and window messages.
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while ((!closed || !exited) && DateTime.UtcNow < deadline && !window.Dispatcher.HasShutdownFinished)
        {
            try { window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); }
            catch (OperationCanceledException) when (window.Dispatcher.HasShutdownStarted) { }
            Thread.Sleep(20);
        }
        if (!closed || !exited || window.IsVisible)
            throw new InvalidOperationException($"Exit should close the window completely: Closed={closed}, Exited={exited}, Visible={window.IsVisible}");
        if (trayMenu != null && !trayMenu.IsDisposed)
            throw new InvalidOperationException("Closing RoutePilot must dispose the tray menu and its handles");
        RunInstanceProbe(SingleInstanceCoordinator.ApplicationKey, "--owner-probe");
    }
}
