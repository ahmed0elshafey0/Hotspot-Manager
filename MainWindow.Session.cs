using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using HotspotManager.Models;
using HotspotManager.Services;
using Windows.Networking.NetworkOperators;

namespace HotspotManager;

public partial class MainWindow
{
    private readonly SemaphoreSlim _routeGate = new(1, 1);
    private bool _exiting;
    private NetworkOperatorTetheringManager? _managedHotspot;

    private bool _routeObserved;
    private bool _startingRoute;
    private int _routeRevision;
    private bool _checkingIcs;
    private long _nextIcsCheck;

    private void ShowRouteState(bool starting, bool active)
    {
        _routeObserved = active && !starting;
        RoutingIndicatorText.Message = starting ? "Starting…" : active ? "Routing active" : "Routing off";
        var fill = starting ? "ResetBrush" : active ? "RouteLive" : "NegativeBrush";
        RoutingIndicator.SetResourceReference(BackgroundProperty, fill);
        RoutingIndicator.SetResourceReference(BorderBrushProperty, fill);
        RoutingIndicator.SetResourceReference(ForegroundProperty, starting ? "RoutePendingInk" : "RouteInk");
    }

    private async Task ShowRouteStartingAsync()
    {
        _startingRoute = true;
        _routeRevision++;
        ShowRouteState(true, false);
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
    }

    private async void RefreshRouteState(bool force = false)
    {
        if (_startingRoute || _exiting) return;
        if (!_ethernetSharingActive)
        {
            try
            {
                var state = (_managedHotspot ?? _tetheringManager)?.TetheringOperationalState;
                ShowRouteState(state == TetheringOperationalState.InTransition, state == TetheringOperationalState.On);
            }
            catch { ShowRouteState(false, false); }
            return;
        }
        if (_checkingIcs || (!force && Environment.TickCount64 < _nextIcsCheck)) return;
        _checkingIcs = true;
        var revision = _routeRevision;
        bool active = false;
        try
        {
            var source = FindAdapterById(_icsSourceAdapterId);
            var target = FindAdapterById(_icsTargetAdapterId);
            if (source != null && target != null)
                active = await Task.Run(() => _icsSharingService.IsPairEnabled(source, target));
        }
        catch { /* Do not report an unverified sharing pair as active. */ }
        finally { _checkingIcs = false; }
        if (_exiting || _startingRoute || revision != _routeRevision || !_ethernetSharingActive) return;
        _nextIcsCheck = Environment.TickCount64 + 5000;
        ShowRouteState(false, active);
    }

    private async Task RunRouteChangeAsync(Func<Task> change)
    {
        if (_exiting || !_routeGate.Wait(0)) return;
        try
        {
            HotspotContentGrid.IsEnabled = false;
            await change();
        }
        finally
        {
            HotspotContentGrid.IsEnabled = true;
            _routeGate.Release();
            _startingRoute = false;
            _routeRevision++;
            _nextIcsCheck = 0;
            RefreshRouteState(true);
        }
    }

    private async Task RecoverGatewayAsync(AdapterRow source, AdapterRow target, EthernetAddressService.LanPlan plan)
    {
        await ShowRouteStartingAsync();
        try
        {
            bool Valid() => !_exiting && _engineSettings.RecoverIcsGateway && _ethernetSharingActive &&
                _fixedIcsPlan == plan && _trafficMonitor?.IsRunning == true && _icsSharingService.IsPairEnabled(source, target);
            await EthernetAddressService.ConfigureAsync(source, target, plan, Valid, recovery: true);
            CheckFixedIcs(source, target, plan);
            RoutingStatusText.Message = T("Restored Ethernet gateway ", "تمت استعادة بوابة إيثرنت ") + plan.Address;
        }
        catch (Exception error)
        {
            if (!_exiting && _ethernetSharingActive) await StopEthernetSharingInternalAsync(error.Message);
            RoutingStatusText.Message = T("Gateway recovery failed. ", "تعذرت استعادة البوابة. ") + error.Message;
        }
    }

    internal async void EnsureStartupRegistration()
    {
        if (!_engineSettings.StartOnLogon) return;
        StartOnLogonToggle.IsEnabled = false;
        try { await Task.Run(() => StartupTask.Configure(true)); }
        catch (Exception ex)
        {
            StartOnLogonToggle.IsChecked = _engineSettings.StartOnLogon = false;
            SaveEngineSettings();
            ThemedMessageDialog.Show(T("Windows startup registration failed. ", "تعذّر إعداد التشغيل مع ويندوز. ") + ex.Message,
                "RoutePilot", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { StartOnLogonToggle.IsEnabled = true; }
    }

    private async void StartupSetting_Click(object sender, RoutedEventArgs e)
    {
        if (sender == StartOnLogonToggle)
        {
            var enabled = StartOnLogonToggle.IsChecked == true;
            StartOnLogonToggle.IsEnabled = false;
            try { await Task.Run(() => StartupTask.Configure(enabled)); }
            catch (Exception ex)
            {
                StartOnLogonToggle.IsChecked = _engineSettings.StartOnLogon;
                ThemedMessageDialog.Show(ex.Message, "RoutePilot", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            finally { StartOnLogonToggle.IsEnabled = true; }
        }
        if (sender == StartOnLogonToggle) _engineSettings.StartOnLogon = StartOnLogonToggle.IsChecked == true;
        _engineSettings.StartInTray = StartInTrayToggle.IsChecked == true;
        _engineSettings.RecoverIcsGateway = RecoverGatewayToggle.IsChecked == true;
        _engineSettings.RestoreRouting = RestoreRoutingToggle.IsChecked == true;
        _engineSettings.CloseToTray = CloseToTrayToggle.IsChecked == true;
        if (!_engineSettings.RestoreRouting) _engineSettings.ResumeSharing = false;
        if (_trafficMonitor?.IsRunning == true) SaveRunningRoute();
        else SaveEngineSettings();
    }

    private void WriteSettings()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_engineSettingsPath)!);
        var temp = _engineSettingsPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_engineSettings));
        File.Move(temp, _engineSettingsPath, true);
    }

    private void SaveEngineSettings()
    {
        try
        {
            WriteSettings();
        }
        catch (Exception ex)
        {
            ThemedMessageDialog.Show("Could not save settings. Changes may be lost on restart.\n" + ex.Message,
                "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // Persist on transitions, since Windows can terminate us without raising Exit.
    private void SaveRunningRoute()
    {
        try { RememberSession(_managedHotspot != null && !_ethernetSharingActive); }
        catch (CryptographicException ex)
        {
            RoutingStatusText.Message = T("Cannot save routing credentials. ", "تعذر حفظ بيانات المشاركة. ") + ex.Message;
        }
    }

    private void ClearResume()
    {
        if (_exiting || !_engineSettings.ResumeSharing) return;
        _engineSettings.ResumeSharing = false;
        SaveEngineSettings();
    }

    private void RememberSession(bool wifiActive)
    {
        var settings = _engineSettings;
        settings.EthernetMode = _ethernetSharingActive || (!wifiActive && OutputModeCombo.SelectedIndex > 0);
        settings.GatewayAddress = settings.EthernetMode ? GatewayIpBox.Text.Trim() : null;
        settings.InternetAdapterId = _icsSourceAdapterId ?? (AdapterSelector.SelectedItem as AdapterRow)?.Id;
        var target = TargetAdapterSelector.SelectedItem as AdapterRow;
        settings.TargetAdapterId = settings.EthernetMode ? _icsTargetAdapterId ?? target?.Id :
            IsWirelessAdapter(target) ? target!.Id : null;
        settings.ResumeSharing = settings.RestoreRouting && !_quotaStopRequested && (wifiActive || _ethernetSharingActive);
        settings.WifiCompatibility = WifiCompatibility.IsChecked == true;
        settings.Ssid = SsidBox.Text.Trim();
        settings.ProtectedPassword = Convert.ToBase64String(ProtectedData.Protect(
            Encoding.UTF8.GetBytes(PasswordBox.Password), null, DataProtectionScope.CurrentUser));
        SaveEngineSettings();
    }

    private async void RestoreSession(object sender, RoutedEventArgs e)
    {
        Loaded -= RestoreSession;
        var settings = _engineSettings;
        SsidBox.Text = settings.Ssid;
        WifiCompatibility.IsChecked = settings.WifiCompatibility;
        if (settings.ProtectedPassword != null)
        {
            try
            {
                PasswordBox.Password = Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(settings.ProtectedPassword), null, DataProtectionScope.CurrentUser));
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                PasswordBox.Clear();
                RoutingStatusText.Message = "Re-enter the hotspot password before starting Wi-Fi sharing.";
                if (!settings.EthernetMode) return;
            }
        }
        if (settings.InternetAdapterId == null) return;
        if (settings.RestoreRouting && settings.ResumeSharing)
        {
            var revision = _routeRevision;
            int stable = 0;
            for (int attempt = 0; attempt < 36; attempt++)
            {
                var upstream = FindAdapterById(settings.InternetAdapterId);
                var output = _targetAdapters.FirstOrDefault(a => SameAdapterId(a.Id, settings.TargetAdapterId ?? ""));
                bool ready = IsUsableInternetSource(upstream) && (settings.EthernetMode
                    ? IsEthernetAdapter(output) && output?.Status == "Up"
                    : settings.TargetAdapterId == null || IsWirelessAdapter(output));
                if (ready)
                {
                    // Windows can report an address and gateway before the connection profile exists.
                    try { _ = CreateManagerForAdapter(upstream!); }
                    catch { ready = false; }
                }
                stable = ready ? stable + 1 : 0;
                if (stable >= 2) break;
                await Task.Delay(2500);
                if (_exiting || revision != _routeRevision || !settings.RestoreRouting ||
                    !ReferenceEquals(settings,_engineSettings) || HotspotContentGrid.IsKeyboardFocusWithin) return;
                RefreshAdapters();
            }
            if (stable < 2)
            {
                RoutingStatusText.Message = T("Saved route unavailable. Connect the original adapters and start sharing.",
                    "المسار المحفوظ غير متاح. وصّل كروت الشبكة الأصلية وابدأ المشاركة.");
                return;
            }
        }
        var source = FindAdapterById(settings.InternetAdapterId);
        var target = _targetAdapters.FirstOrDefault(a => SameAdapterId(a.Id, settings.TargetAdapterId ?? ""));
        if (source != null)
        {
            AdapterSelector.SelectedItem = source;
            _sourceSelectionExplicit = true;
        }
        var resume = settings.ResumeSharing && settings.RestoreRouting;
        var exactPair = source != null && (settings.EthernetMode ? target != null :
            settings.TargetAdapterId == null || IsWirelessAdapter(target));
        var canResume = RestoreRouteSelection(source, target);
        if (!resume) return;
        if (settings.EthernetMode && source != null && target != null && IsUsableInternetSource(source) &&
            AdapterSelector.SelectedItem == source && TargetAdapterSelector.SelectedItem == target &&
            IsTargetEthernetSelected() && IsEthernetAdapter(target) &&
            GatewayIpBox.Text.Trim() == (settings.GatewayAddress ?? "").Trim())
        {
            var route = WebRoute();
            try { await RunRouteChangeAsync(() => StartWiredAsync(route)); }
            catch (Exception ex) { RoutingStatusText.Message = ex.Message; }
            return;
        }
        if (!canResume || !exactPair)
        {
            GoToRouting_Click(this, e);
            return;
        }
        if (!settings.EthernetMode) await RunRouteChangeAsync(StartHotspotAsync);
    }

    private bool RestoreRouteSelection(AdapterRow? source, AdapterRow? target)
    {
        var settings = _engineSettings;
        var wired = settings.EthernetMode;
        if (!wired && !IsWirelessAdapter(target)) target = _targetAdapters.FirstOrDefault(IsWirelessAdapter);
        _suppressTargetModeSync = true;
        try
        {
            OutputModeCombo.SelectedIndex = wired ? 1 : 0;
            TargetAdapterSelector.SelectedItem = target;
        }
        finally { _suppressTargetModeSync = false; }
        UpdateRoutingSummary();
        if (source == null || !IsUsableInternetSource(source) || AdapterSelector.SelectedItem != source ||
            (target == null && wired) ||
            TargetAdapterSelector.SelectedItem != target || wired != IsTargetEthernetSelected())
        {
            RoutingStatusText.Message = "Sharing paused. Check the saved network adapters.";
            return false;
        }
        if (!wired) return true;
        RoutingStatusText.Message = "Review Gateway IPv4 and click Start sharing to enable ICS.";
        return false;
    }

    private static async Task StopWifiAsync(NetworkOperatorTetheringManager manager)
    {
        if (manager.TetheringOperationalState == TetheringOperationalState.Off) return;
        var result = await manager.StopTetheringAsync();
        if (manager.TetheringOperationalState != TetheringOperationalState.Off)
            throw new InvalidOperationException($"Windows could not confirm shutdown: {result.Status} {result.AdditionalErrorMessage}");
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => ExitFromTray();

    private void ExitFromTray()
    {
        // Enter the WPF synchronization context even when invoked by a native
        // tray callback. All continuations after the first paint belong here.
        Dispatcher.Invoke(() => { _ = ExitCoreAsync(null); }, System.Windows.Threading.DispatcherPriority.Send);
    }

    private async Task ExitCoreAsync(string? installerPath, string? digest = null)
    {
        if (_exiting) return;
        _exiting = true;
        _transfer?.Cancel();
        // Keep the active theme intact. A disabled Window applies Windows'
        // disabled brushes to the navigation rail and the routing indicator.
        AppContent.IsHitTestVisible = false;
        InstallHeading.Text = installerPath==null ? T("Closing RoutePilot","جارٍ إغلاق RoutePilot") :
            T($"Preparing RoutePilot {_pendingUpdate?.Version}", $"تجهيز RoutePilot {_pendingUpdate?.Version}");
        InstallOverlay.Visibility = Visibility.Visible;
        InstallOverlay.Focus();
        try
        {
            if(installerPath==null)
            {
                RoutingIndicatorText.Message=T("Closing…","جارٍ الإغلاق…");
                await ShowInstallStageAsync(T("Saving settings and usage…","جارٍ حفظ الإعدادات والاستهلاك…"));
            }
            // Keep the verified file locked against writes and replacement through process creation.
            using var stream = installerPath == null ? null : File.OpenRead(installerPath);
            if (stream != null)
            {
                await ShowInstallStageAsync(T("Verifying the downloaded update…","جارٍ التحقق من ملف التحديث…"));
                var hash = await SHA256.HashDataAsync(stream);
                if (!CryptographicOperations.FixedTimeEquals(hash, Convert.FromHexString(digest!)))
                    throw new InvalidDataException(T("The installer changed. Download it again.","تغيّر ملف التثبيت. أعد تنزيله."));
                await ShowInstallStageAsync(T("Waiting for routing and saving settings…","جارٍ انتظار التوجيه وحفظ الإعدادات…"));
            }
            await FinishExitAsync(installerPath);
        }
        catch (Exception ex) when (installerPath != null && !_reallyClosing && (ex is IOException or UnauthorizedAccessException or CryptographicException or FormatException or InvalidDataException))
        {
            ClearPending();
            DownloadUpdateButton.Visibility = Visibility.Visible;
            UpdateStatusText.Message = ex.Message;
            ThemedMessageDialog.Show(ex.Message,T("Update verification failed","فشل التحقق من التحديث"),MessageBoxButton.OK,MessageBoxImage.Error);
        }
        finally
        {
            if (!_reallyClosing)
            {
                InstallOverlay.Visibility = Visibility.Collapsed;
                AppContent.IsHitTestVisible = true;
                _exiting = false;
                RefreshRouteState(true);
            }
        }
    }

    private async Task FinishExitAsync(string? installerPath)
    {
        await _routeGate.WaitAsync();
        try
        {
            var wifiActive = _managedHotspot?.TetheringOperationalState == TetheringOperationalState.On;
            try
            {
                if (wifiActive || _ethernetSharingActive || !_engineSettings.ResumeSharing)
                    RememberSession(wifiActive);
            }
            catch (CryptographicException ex)
            {
                ThemedMessageDialog.Show("Could not protect the hotspot password. Session settings were not saved.\n" + ex.Message,
                    "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            if (_ethernetSharingActive || _managedHotspot != null)
                await ShowInstallStageAsync(T("Stopping Internet sharing…","جارٍ إيقاف مشاركة الإنترنت…"));
            if (_ethernetSharingActive)
            {
                await StopWiredRouteAsync(background: true);
                _ethernetSharingActive = false;
            }
            if (_managedHotspot != null) await StopWifiAsync(_managedHotspot);
            if(installerPath==null)
                await ShowInstallStageAsync(T("Finishing and closing…","جارٍ إنهاء الحفظ والإغلاق…"));
        }
        catch (Exception ex)
        {
            ShowFromTray();
            ThemedMessageDialog.Show("Sharing may still be active. Monitoring will stay open. Check Windows and retry Exit.\n" + ex.Message,
                "Could not stop sharing", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        finally { _routeGate.Release(); }

        try
        {
            if (installerPath != null)
            {
                await ShowInstallStageAsync(T("Opening Setup… RoutePilot will close. Approve the Windows prompt if asked.",
                    "جارٍ فتح المثبّت… سيُغلق RoutePilot. وافق على طلب ويندوز إذا ظهر."));
                await Task.Run(() =>
                {
                    using var installer = Process.Start(new ProcessStartInfo(installerPath)
                    {
                        UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(installerPath)!
                    }) ?? throw new InvalidOperationException("Setup could not start.");
                });
            }
        }
        catch (Exception ex)
        {
            ShowFromTray();
            UpdateRoutingModeControls();
            ThemedMessageDialog.Show("Sharing stopped. Could not start Setup. Please retry.\n" + ex.Message,
                "Install update", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        _reallyClosing = true;
        Close();
        System.Windows.Application.Current?.Shutdown();
    }
}
