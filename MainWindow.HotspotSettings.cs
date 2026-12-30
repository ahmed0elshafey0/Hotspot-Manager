using HotspotManager.Engine;
using HotspotManager.Services;
using System.Security.Cryptography;
using System.Text;
using System.Windows;

namespace HotspotManager;

public partial class MainWindow
{
    private bool _wifiDraft;
    private (string Text, int Unit) _savedSessionLimit;
    private (string Text, int Unit) SessionInput => (TotalQuotaBox.Text, TotalQuotaUnitCombo.SelectedIndex);
    private bool HotspotBusy => _exiting || _startingRoute || _waitingForRoute || _restoringRoute ||
        _routeGate.CurrentCount == 0 || _managedHotspot != null || _ethernetSharingActive || _routeObserved;

    private void DisplaySessionLimit()
    {
        TotalQuotaBox.Text = (_quotaState.TotalQuotaGb * 1024m).ToString("0.############################");
        TotalQuotaUnitCombo.SelectedIndex = 0;
        _savedSessionLimit = SessionInput;
    }

    internal static long SessionLimitBytes(decimal value, string? unit)
    {
        if (unit is not ("MB" or "GB") || value is < 0 or > 100000000 ||
            (value > 0 && QuotaToBytes(value, unit) < 1)) throw new ArgumentException();
        return (long)QuotaToBytes(value, unit);
    }

    private void SaveSessionLimit(long bytes, bool fromWeb)
    {
        var previous = _quotaState.TotalQuotaGb;
        _quotaState.TotalQuotaGb = bytes / 1073741824m;
        try { SaveQuotaState(strict: true); }
        catch { _quotaState.TotalQuotaGb = previous; throw; }
        _routeRevision++;
        if (fromWeb) DisplaySessionLimit();
        else _savedSessionLimit = SessionInput;
        _quotaStopRequested = false;
        _trafficEngine.SetTotalQuota(bytes, !_ethernetSharingActive);
        _trafficMonitor?.SetTotalQuota(bytes, !_ethernetSharingActive);
        UpdateQuotaStatus();
        if (_databaseReady) _database.RecordEvent(null,"GLOBAL_QUOTA_CHANGED",
            bytes == 0 ? "Hotspot session limit disabled." : $"Hotspot session limit set to {bytes} bytes.");
    }

    internal static string ValidateNetwork(string? ssid, string? password)
    {
        string name = ssid?.Trim() ?? "";
        if (name.Length is < 1 or > 32 || Encoding.UTF8.GetByteCount(name) > 32 || name.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(password) || password.Length is < 8 or > 63 || password.Any(char.IsControl))
            throw new ArgumentException();
        return name;
    }

    internal static string ProtectNetwork(string password)
    {
        var bytes = Encoding.UTF8.GetBytes(password);
        try { return Convert.ToBase64String(ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private void SaveNetwork(string? ssid, string? password)
    {
        var name = ValidateNetwork(ssid, password);
        var encrypted = ProtectNetwork(password!);
        var old = (_engineSettings.Ssid, _engineSettings.ProtectedPassword);
        (_engineSettings.Ssid, _engineSettings.ProtectedPassword) = (name, encrypted);
        try { WriteSettings(); }
        catch { (_engineSettings.Ssid, _engineSettings.ProtectedPassword) = old; throw; }
        SsidBox.Text = name;
        PasswordBox.Password = password!;
        _wifiDraft = false;
        _routeRevision++;
    }

    private void SaveNetwork_Click(object sender, RoutedEventArgs e)
    {
        if (HotspotBusy) { RoutingStatusText.Message = T("Stop sharing first.", "أوقف المشاركة أولًا."); return; }
        try
        {
            SaveNetwork(SsidBox.Text,PasswordBox.Password);
            RoutingStatusText.Message = T("Saved for the next hotspot session.", "تم الحفظ لجلسة الواي فاي القادمة.");
        }
        catch (ArgumentException) { RoutingStatusText.Message = T("Use a name up to 32 UTF-8 bytes and a password of 8–63 characters.", "استخدم اسمًا حتى 32 بايت وكلمة مرور من 8 إلى 63 حرفًا."); }
        catch { RoutingStatusText.Message = T("Could not save hotspot settings.", "تعذر حفظ إعدادات نقطة الاتصال."); }
    }

    private void ChangeHotspot(WebCommand c)
    {
        if (HotspotBusy) throw new SharingBusyException();
        if (!c.Consent || c.RouteToken != CurrentRouteToken() || OutputModeCombo.SelectedIndex != 0 ||
            (c.Action == "wifiCredentials" ? _wifiDraft : _savedSessionLimit != SessionInput))
            throw new DashboardConflictException();
        if (c.Action == "wifiCredentials") SaveNetwork(c.Ssid, c.Passphrase);
        else SaveSessionLimit(SessionLimitBytes(c.SessionAmount ?? throw new ArgumentException(),c.Unit), true);
    }
}
