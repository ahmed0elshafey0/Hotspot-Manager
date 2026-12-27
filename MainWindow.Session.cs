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
        settings.StaticGatewayMode = StaticGatewaySelected;
        settings.GatewayAddress = _staticGateway.Gateway;
        settings.InternetAdapterId = _icsSourceAdapterId ?? (AdapterSelector.SelectedItem as AdapterRow)?.Id;
        settings.TargetAdapterId = _icsTargetAdapterId ?? (TargetAdapterSelector.SelectedItem as AdapterRow)?.Id;
        settings.ResumeSharing = !_quotaStopRequested && (_ethernetSharingActive || wifiActive);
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
        OutputModeCombo.SelectedIndex = settings.StaticGatewayMode ? 2 : settings.EthernetMode ? 1 : 0;
        TargetAdapterSelector.SelectedItem = target ?? (settings.StaticGatewayMode && !settings.ResumeSharing
            ? PreferredWiredTarget(source) : null);
        UpdateRoutingModeControls();
        if (!settings.ResumeSharing) return;
        // Consume this request once. A later manual stop or crash must not restart an old share.
        settings.ResumeSharing = false;
        SaveEngineSettings();
        if (source == null || !IsUsableInternetSource(source) ||
            (target == null && (settings.EthernetMode || settings.TargetAdapterId != null)) ||
            (settings.StaticGatewayMode && (target?.IPv4 != settings.GatewayAddress || !StaticGatewaySelected)) ||
            settings.EthernetMode != IsTargetEthernetSelected())
        {
            RoutingStatusText.Text = "Sharing was not resumed. Check the saved network adapters.";
            GoToRouting_Click(this, e);
            return;
        }
        if (settings.EthernetMode)
            await RunRouteChangeAsync(() => StartEthernetSharingAsync(resuming: true));
        else
            await RunRouteChangeAsync(StartHotspotAsync);
    }

    private static async Task StopWifiAsync(NetworkOperatorTetheringManager manager)
    {
        if (manager.TetheringOperationalState == TetheringOperationalState.Off) return;
        var result = await manager.StopTetheringAsync();
        if (manager.TetheringOperationalState != TetheringOperationalState.Off)
            throw new InvalidOperationException($"Windows could not confirm shutdown: {result.Status} {result.AdditionalErrorMessage}");
    }

    private void Exit_Click(object sender, RoutedEventArgs e) => ExitFromTray();

    private async void ExitFromTray()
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

        _reallyClosing = true;
        Close();
        System.Windows.Application.Current?.Shutdown();
    }
}
