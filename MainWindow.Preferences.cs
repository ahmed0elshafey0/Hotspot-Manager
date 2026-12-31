using HotspotManager.Services;
using System.Windows;

namespace HotspotManager;

internal sealed record HostPreferences(bool Icons, bool Notifications, bool Quota, bool Connections, bool Updates, bool Background,
    bool StartOnLogon, bool StartInTray, bool RestoreRouting, bool RecoverGateway, bool CloseToTray,
    bool AutoCheck, bool AutoDownload, string DesktopLanguage, string DesktopTheme);

public partial class MainWindow
{
    private HostPreferences CurrentPreferences() => new(_engineSettings.FetchSiteIcons,
        _engineSettings.NotificationsEnabled, _engineSettings.QuotaNotificationsEnabled,
        _engineSettings.ConnectionNotificationsEnabled, _engineSettings.UpdateNotificationsEnabled,
        _engineSettings.BackgroundNotificationsEnabled, _engineSettings.StartOnLogon,
        _engineSettings.StartInTray, _engineSettings.RestoreRouting, _engineSettings.RecoverIcsGateway,
        _engineSettings.CloseToTray, _autoCheckUpdates, _autoDownloadUpdates,
        _engineSettings.InterfaceLanguage, _engineSettings.InterfaceTheme);

    private bool _applyingAppearance;
    private void ChangeAppearance(WebCommand command)
    {
        if(!command.Consent)throw new ArgumentException();
        if(_applyingAppearance || _groupDraft!=null || GroupHost.Content is GroupsEditor ||
            !string.IsNullOrWhiteSpace(PolicyDomain.Text)||!string.IsNullOrWhiteSpace(WebsiteDomainBox.Text))
            throw new DashboardConflictException();
        var language=command.Preference=="desktopLanguage";
        string[] choices=language?["en","ar"]:["mint","blue","dark","redwood"];
        var index=Array.IndexOf(choices,command.Appearance);
        if(index<0)throw new ArgumentException();
        System.Windows.Controls.Primitives.Selector picker=language?LanguageSelector:ThemeSelector;
        var old=picker.SelectedIndex;
        if(index==old)return;
        _applyingAppearance=true;
        try
        {
            picker.SelectedIndex=index;
            WriteSettings();
        }
        catch { picker.SelectedIndex=old;throw; }
        finally { _applyingAppearance=false; }
    }

    private void SavePreferences(HostPreferences next)
    {
        var old = CurrentPreferences();
        void Assign(HostPreferences value)
        {
            _engineSettings.FetchSiteIcons = value.Icons;
            _engineSettings.NotificationsEnabled = value.Notifications;
            _engineSettings.QuotaNotificationsEnabled = value.Quota;
            _engineSettings.ConnectionNotificationsEnabled = value.Connections;
            _engineSettings.UpdateNotificationsEnabled = value.Updates;
            _engineSettings.BackgroundNotificationsEnabled = value.Background;
        }
        Assign(next);
        try { WriteSettings(); }
        catch { Assign(old); throw; }
        finally
        {
            SiteIconsToggle.IsChecked = _engineSettings.FetchSiteIcons;
            RefreshNotificationControls();
        }
        foreach (var item in _activeNotifications.ToArray())
            if (!_engineSettings.AllowsNotification(item.Kind)) item.Toast.Close();
        if (old.Icons == next.Icons) return;
        SiteIcons.Shared.Enable(next.Icons);
        foreach (var grid in new[]{ SiteVisitsReportGrid, TopDomainsReportGrid, WebsiteBlockRulesGrid, PolicyList })
            grid.Items.Refresh();
    }

    private void SaveDesktopPreferences(HostPreferences next)
    {
        try { SavePreferences(next); }
        catch (Exception ex)
        {
            RouteNotice(T("Could not save preferences. ","تعذّر حفظ التفضيلات. ") + ex.Message,
                T("Settings","الإعدادات"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // Use only the existing local task and executable. Never accept a command or path from a client.
    internal async Task ChangeLogonAsync(bool enabled, Action<bool> configure)
    {
        if (!StartOnLogonToggle.IsEnabled) throw new DashboardConflictException();
        var old = _engineSettings.StartOnLogon;
        StartOnLogonToggle.IsEnabled = false;
        try
        {
            await Task.Run(() => configure(enabled));
            try
            {
                if (_exiting || old != _engineSettings.StartOnLogon) throw new DashboardConflictException();
                _engineSettings.StartOnLogon = enabled;
                WriteSettings();
            }
            catch
            {
                _engineSettings.StartOnLogon = old;
                await Task.Run(() => configure(old));
                throw;
            }
        }
        finally
        {
            StartOnLogonToggle.IsChecked = _engineSettings.StartOnLogon;
            StartOnLogonToggle.IsEnabled = true;
        }
    }

    private void SetBackground(HostPreferences value)
    {
        var old = CurrentPreferences();
        var resume = _engineSettings.ResumeSharing;
        void Assign(HostPreferences prefs)
        {
            _engineSettings.StartInTray = prefs.StartInTray;
            _engineSettings.CloseToTray = prefs.CloseToTray;
            _engineSettings.RestoreRouting = prefs.RestoreRouting;
            _engineSettings.RecoverIcsGateway = prefs.RecoverGateway;
        }
        try
        {
            Assign(value);
            if (!value.RestoreRouting) _engineSettings.ResumeSharing = false;
            WriteSettings();
        }
        catch { Assign(old); _engineSettings.ResumeSharing = resume; throw; }
        finally
        {
            StartInTrayToggle.IsChecked = _engineSettings.StartInTray;
            CloseToTrayToggle.IsChecked = _engineSettings.CloseToTray;
            RestoreRoutingToggle.IsChecked = _engineSettings.RestoreRouting;
            RecoverGatewayToggle.IsChecked = _engineSettings.RecoverIcsGateway;
        }
        if (old.RestoreRouting && !value.RestoreRouting && _waitingForRoute) RouteEdited();
    }

    private async Task ChangePreference(WebCommand command)
    {
        var current = CurrentPreferences();
        if (command.ExpectedPreferences != current) throw new DashboardConflictException();
        if(command.Preference is "desktopLanguage" or "desktopTheme")
        {
            ChangeAppearance(command);
            return;
        }
        if (command.PreferenceValue is not bool value) throw new ArgumentException();
        switch (command.Preference)
        {
            case "startOnLogon" when command.Consent:
                await ChangeLogonAsync(value, enabled => StartupTask.Configure(enabled));
                return;
            case "startInTray": SetBackground(current with { StartInTray=value }); return;
            case "closeToTray": SetBackground(current with { CloseToTray=value }); return;
            case "restoreRouting" or "recoverGateway" when command.Consent:
                if (_restoringRoute || _startingRoute || _routeGate.CurrentCount==0 ||
                    _ethernetSharingActive || _managedHotspot!=null || _trafficMonitor?.IsRunning==true)
                    throw new SharingBusyException();
                SetBackground(command.Preference=="restoreRouting" ? current with { RestoreRouting=value }
                    : current with { RecoverGateway=value });
                return;
            case "autoCheck":
                SetUpdatePreferences(value, value && current.AutoDownload);
                return;
            case "autoDownload" when !value || command.Consent:
                SetUpdatePreferences(value || current.AutoCheck, value);
                return;
        }
        SavePreferences(command.Preference switch
        {
            "icons" when !value || command.Consent => current with { Icons=value },
            "notifications" => current with { Notifications=value },
            "quota" => current with { Quota=value },
            "connections" => current with { Connections=value },
            "updates" => current with { Updates=value },
            "background" => current with { Background=value },
            _ => throw new ArgumentException()
        });
    }
}
