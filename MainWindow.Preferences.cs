using HotspotManager.Services;
using System.Windows;

namespace HotspotManager;

internal sealed record HostPreferences(bool Icons, bool Notifications, bool Quota, bool Connections, bool Updates, bool Background);

public partial class MainWindow
{
    private HostPreferences CurrentPreferences() => new(_engineSettings.FetchSiteIcons,
        _engineSettings.NotificationsEnabled, _engineSettings.QuotaNotificationsEnabled,
        _engineSettings.ConnectionNotificationsEnabled, _engineSettings.UpdateNotificationsEnabled,
        _engineSettings.BackgroundNotificationsEnabled);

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

    private void ChangePreference(WebCommand command)
    {
        var current = CurrentPreferences();
        if (command.ExpectedPreferences != current) throw new DashboardConflictException();
        if (command.PreferenceValue is not bool value) throw new ArgumentException();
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
