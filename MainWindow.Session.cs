using System.IO;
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
        }
    }

    private void SaveEngineSettings()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_engineSettingsPath)!);
            var temp = _engineSettingsPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_engineSettings));
            File.Move(temp, _engineSettingsPath, true);
        }
        catch (Exception ex)
        {
            ThemedMessageDialog.Show("Could not save settings. Changes may be lost on restart.\n" + ex.Message,
                "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void RememberSession(bool wifiActive)
    {
        var settings = _engineSettings;
        settings.EthernetMode = _ethernetSharingActive || (!wifiActive && OutputModeCombo.SelectedIndex > 0);
        // While sharing, the running engine is authoritative, not the combo box.
        settings.StaticGatewayMode = settings.EthernetMode &&
            (_ethernetSharingActive ? _staticGateway.Active : StaticGatewaySelected);
        settings.GatewayAddress = settings.StaticGatewayMode
            ? _staticGateway.Gateway ?? GatewayIpBox.Text.Trim()
            : null;
        settings.InternetAdapterId = _icsSourceAdapterId ?? (AdapterSelector.SelectedItem as AdapterRow)?.Id;
        settings.TargetAdapterId = _icsTargetAdapterId ?? (TargetAdapterSelector.SelectedItem as AdapterRow)?.Id;
        settings.ResumeSharing = !_quotaStopRequested && ((_ethernetSharingActive && settings.StaticGatewayMode) || wifiActive);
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
                RoutingStatusText.Text = "Re-enter the hotspot password before starting Wi-Fi sharing.";
                if (!settings.EthernetMode) return;
            }
        }
        if (settings.InternetAdapterId == null) return;
        var source = FindAdapterById(settings.InternetAdapterId);
        var target = _targetAdapters.FirstOrDefault(a => SameAdapterId(a.Id, settings.TargetAdapterId ?? ""));
        if (source != null)
        {
            AdapterSelector.SelectedItem = source;
            _sourceSelectionExplicit = true;
        }
        var resume = settings.ResumeSharing;
        if (resume)
        {
            settings.ResumeSharing = false;
            SaveEngineSettings();
        }
        var canResume = RestoreRouteSelection(source, target);
        if (!resume) return;
        if (!canResume)
        {
            GoToRouting_Click(this, e);
            return;
        }
        if (settings.EthernetMode)
            await RunRouteChangeAsync(() => StartEthernetSharingAsync(resuming: true));
        else
            await RunRouteChangeAsync(StartHotspotAsync);
    }

    private bool RestoreRouteSelection(AdapterRow? source, AdapterRow? target)
    {
        var settings = _engineSettings;
        var wired = settings.EthernetMode;
        // An old ICS session must never authorize replacing a user's LAN address.
        var preferStatic = wired && (settings.StaticGatewayMode ||
            (target != null && WiredModeFor(target) == 2));
        _suppressTargetModeSync = true;
        try
        {
            OutputModeCombo.SelectedIndex = preferStatic ? 2 : wired ? 1 : 0;
            TargetAdapterSelector.SelectedItem = target;
        }
        finally { _suppressTargetModeSync = false; }
        UpdateRoutingSummary();
        if (source == null || !IsUsableInternetSource(source) || AdapterSelector.SelectedItem != source ||
            (target == null && (wired || settings.TargetAdapterId != null)) ||
            TargetAdapterSelector.SelectedItem != target || wired != IsTargetEthernetSelected())
        {
            RoutingStatusText.Text = "Sharing paused. Check the saved network adapters.";
            return false;
        }
        if (!wired) return true;
        if (!settings.StaticGatewayMode)
        {
            RoutingStatusText.Text = "Check Gateway IPv4 and click Start sharing. A fixed address uses NAT. Blank uses Windows ICS.";
            return false;
        }
        if (!StaticGatewaySelected || target == null || !StaticGatewayService.IsCandidate(target) ||
            target.IPv4 != settings.GatewayAddress)
        {
            RoutingStatusText.Text = $"Sharing paused. Restore {settings.GatewayAddress} on {target?.Name} with no default gateway, then refresh and start Static Gateway.";
            return false;
        }
        return true;
    }

    private static async Task StopWifiAsync(NetworkOperatorTetheringManager manager)
    {
        if (manager.TetheringOperationalState == TetheringOperationalState.Off) return;
        var result = await manager.StopTetheringAsync();
        if (manager.TetheringOperationalState != TetheringOperationalState.Off)
            throw new InvalidOperationException($"Windows could not confirm shutdown: {result.Status} {result.AdditionalErrorMessage}");
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => ExitFromTray();

    private async void ExitFromTray() => await ExitCoreAsync(null);

    private async Task ExitCoreAsync(Action? launchInstaller)
    {
        if (_exiting) return;
        _exiting = true;
        IsEnabled = false;
        await _routeGate.WaitAsync();
        try
        {
            var wifiActive = _managedHotspot?.TetheringOperationalState == TetheringOperationalState.On;
            try { RememberSession(wifiActive); }
            catch (CryptographicException ex)
            {
                ThemedMessageDialog.Show("Could not protect the hotspot password. Session settings were not saved.\n" + ex.Message,
                    "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            if (_ethernetSharingActive)
            {
                await StopWiredRouteAsync();
                _ethernetSharingActive = false;
            }
            if (_managedHotspot != null) await StopWifiAsync(_managedHotspot);
        }
        catch (Exception ex)
        {
            IsEnabled = true;
            _exiting = false;
            ShowFromTray();
            ThemedMessageDialog.Show("Sharing may still be active. Monitoring will stay open. Check Windows and retry Exit.\n" + ex.Message,
                "Could not stop sharing", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        finally { _routeGate.Release(); }

        try { launchInstaller?.Invoke(); }
        catch (Exception ex)
        {
            IsEnabled = true;
            _exiting = false;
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
