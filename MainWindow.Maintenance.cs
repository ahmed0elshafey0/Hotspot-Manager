using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Windows;
using HotspotManager.Engine;
using HotspotManager.Services;

namespace HotspotManager;

public partial class MainWindow
{
    internal sealed record Profile(int Version, DeviceBackup Backup, EngineSettings Options,
        Dictionary<string,bool> FullRules, decimal TotalGb, GroupPolicies? Groups=null);

    private Profile ExportProfile()
    {
        var copy = JsonSerializer.Deserialize<EngineSettings>(JsonSerializer.Serialize(_engineSettings))!;
        copy.WebAccounts=[];
        copy.FetchSiteIcons=false;
        copy.ProtectedPassword = copy.WebCredential = copy.WebAddress = null;
        copy.StartOnLogon = copy.ResumeSharing = copy.RecoverIcsGateway = false;
        copy.RetentionDays = 0;
        return new(1,CreateDeviceBackup(),copy,
            _database.GetWebsiteBlockRules().ToDictionary(r=>r.Domain,r=>r.IsEnabled),_quotaState.TotalQuotaGb,_quotaState.Policies);
    }

    private void ExportProfile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter="RoutePilot (*.json)|*.json", FileName="RoutePilot-profile.json" };
        if (!_databaseReady || dialog.ShowDialog(this)!=true) return;
        var temp = dialog.FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp,JsonSerializer.Serialize(ExportProfile()));
            File.Move(temp,dialog.FileName,true);
            HealthResult.Text=T("Profile saved without credentials.","حُفظت الإعدادات دون بيانات الدخول.");
        }
        catch (Exception ex) { HealthResult.Text=ex.Message; }
        finally { try { File.Delete(temp); } catch (IOException) { } }
    }

    internal static Profile ReadProfile(string json)
    {
        using var document=JsonDocument.Parse(json);
        static void CheckKeys(JsonElement element)
        {
            if (element.ValueKind==JsonValueKind.Object)
            {
                var keys=new HashSet<string>(StringComparer.Ordinal);
                foreach(var item in element.EnumerateObject())
                {
                    if (!keys.Add(item.Name)) throw new InvalidDataException("Duplicate profile field");
                    CheckKeys(item.Value);
                }
            }
            else if (element.ValueKind==JsonValueKind.Array)
                foreach(var item in element.EnumerateArray()) CheckKeys(item);
        }
        CheckKeys(document.RootElement);
        if (!document.RootElement.TryGetProperty("TotalGb",out _)) throw new InvalidDataException();
        var profile=document.Deserialize<Profile>() ?? throw new InvalidDataException();
        var next=profile.Options;
        if (next.TotalSessionQuotaBytes<0 || profile.FullRules.Count>10000 || next.SiteRules.Count>10000 ||
            profile.Backup.Day==default || profile.Backup.Devices.Length>10000)
            throw new InvalidDataException("Invalid profile limits");
        var devices=profile.Backup.Devices.Select(d=>d.Mac).ToHashSet(StringComparer.OrdinalIgnoreCase);
        profile.Groups?.Validate(m=>IsValidUnicastMac(m) && devices.Contains(m),DateTime.Today);
        if (profile.Version!=1 || profile.TotalGb is <0 or > 8000000 || profile.Backup.Version!=1 ||
            next.InterfaceLanguage is not ("ar" or "en") || next.InterfaceTheme is not ("mint" or "blue" or "dark" or "redwood") ||
            next.DeviceBlockGroups.Keys.Any(m=>!IsValidUnicastMac(m)) ||
            next.SiteRules.Select(r=>r.Id).Distinct().Count()!=next.SiteRules.Count ||
            next.SiteRules.Any(r=>r.Limited || r.Down!=0 || r.Up!=0 || r.Id==Guid.Empty || r.Days is <0 or >127 ||
                r.Start is <0 or >1439 || r.End is <0 or >1439 || (r.Days==0 ? r.Clients.Length==0 : r.Start==r.End) ||
                r.Clients.Any(m=>!IsValidUnicastMac(m)) || NormalizeWebsiteDomain(r.Domain)!=r.Domain) ||
            profile.FullRules.Keys.Any(d=>NormalizeWebsiteDomain(d)!=d) ||
            new[]{next.PrimaryDns,next.SecondaryDns,next.GatewayAddress}.Any(a=>!string.IsNullOrEmpty(a)&&!IPAddress.TryParse(a,out _)))
            throw new InvalidDataException("Invalid profile");
        if (profile.Backup.Devices.Length>0) ReadDeviceBackup(document.RootElement.GetProperty("Backup").GetRawText());
        return profile;
    }

    private void ApplyProfile(Profile profile, Action? validate=null)
    {
        var next=profile.Options;
        var old=_engineSettings;
        next.WebAccounts=old.WebAccounts;
        next.FetchSiteIcons=old.FetchSiteIcons;
        next.WebCredential=old.WebCredential;
        next.WebAddress=old.WebAddress;
        next.WebPort=old.WebPort;
        next.IdleMinutes=old.IdleMinutes;
        next.MaxSessionHours=old.MaxSessionHours;
        next.AllowRememberMe=old.AllowRememberMe;
        next.RenewSession=old.RenewSession;
        next.LogoutOnIdle=old.LogoutOnIdle;
        next.ProtectedPassword=old.ProtectedPassword;
        next.Ssid=old.Ssid;
        next.StartOnLogon=old.StartOnLogon;
        next.RecoverIcsGateway=old.RecoverIcsGateway;
        next.RetentionDays=old.RetentionDays;
        next.ResumeSharing=false;
        _engineSettings=next;
        try
        {
            RestoreDeviceBackup(profile.Backup,profile.FullRules,profile.TotalGb,profile.Groups, includeSettings:true, validate:validate);
        }
        catch { _engineSettings=old; throw; }
        ThemeSelector.SelectedIndex=next.InterfaceTheme switch { "blue"=>1,"dark"=>2,"redwood"=>3,_=>0 };
        LanguageSelector.SelectedIndex=next.InterfaceLanguage=="ar"?1:0;
        LoadEngineSettings();
        StartInTrayToggle.IsChecked=next.StartInTray;
        RestoreRoutingToggle.IsChecked=next.RestoreRouting;
        CloseToTrayToggle.IsChecked=next.CloseToTray;
        WebsiteFiltersToggle.IsChecked=next.WebsiteFiltersEnabled;
        AdultSitesToggle.IsChecked=next.BlockAdultSites;
        QuicToggle.IsChecked=next.ReduceQuicDiscovery;
        SecureDnsToggle.IsChecked=next.LimitEncryptedDns;
        NdpiToggle.IsChecked=next.UseNdpi;
        LocalDnsToggle.IsChecked=next.LocalDnsEnabled;
        _trafficEngine.SetTotalQuota((long)QuotaToBytes(profile.TotalGb,"GB"),true);
        DisplaySessionLimit();
        LoadManagementDeviceRows([]);
        PoliciesChanged();
    }

    private void ImportProfile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter="RoutePilot (*.json)|*.json" };
        if (!_databaseReady || dialog.ShowDialog(this)!=true) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > 16777216) throw new InvalidDataException();
            var profile=ReadProfile(File.ReadAllText(dialog.FileName));
            if (ThemedMessageDialog.Show(T("Merge devices and full rules, replace schedules, quotas, groups and preferences? Only import a trusted profile. Stop sharing first.",
                "هل تريد دمج الأجهزة والحظر الكلي واستبدال الجداول والحصص والمجموعات والتفضيلات؟ أوقف المشاركة أولًا واختر ملفًا موثوقًا فقط."),
                "RoutePilot",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            ApplyProfile(profile);
            HealthResult.Text=T("Profile imported. Check adapter selection before sharing.","تم الاستيراد. راجع المحوّلات قبل المشاركة.");
        }
        catch (Exception ex) { HealthResult.Text=ex.Message; }
    }

    private sealed record SystemSample(double Cpu, double MemoryMiB, int Handles, string Storage,
        bool Https, bool Ics, bool Capture, bool Filtering, bool Classifier, bool Dns, bool LanRule, string? Fingerprint);
    private Task<SystemSample>? _healthSample;
    private long _healthSampleTime;
    private Task<SystemSample> ReadHealthAsync()
    {
        // Coalesce simultaneous callers so a refresh cannot queue repeated SQLite checks.
        if (_healthSample is { IsCompleted:false } ||
            (_healthSample is { IsCompletedSuccessfully:true } && Environment.TickCount64-_healthSampleTime<3000 &&
             _healthSample.Result.Fingerprint==_web?.Fingerprint && _healthSample.Result.LanRule==_allowLan))
            return _healthSample;
        _healthSampleTime=Environment.TickCount64;
        return _healthSample=MeasureHealthAsync();
    }

    private async Task<SystemSample> MeasureHealthAsync()
    {
        using var process=Process.GetCurrentProcess();
        var start=process.TotalProcessorTime;
        var elapsed=Stopwatch.StartNew();
        var storage=Task.Run(_database.CheckStorage);
        await Task.Delay(500);
        var result=await storage;
        process.Refresh();
        var cpu=(process.TotalProcessorTime-start).TotalMilliseconds/elapsed.Elapsed.TotalMilliseconds/Environment.ProcessorCount;
        // Do not return raw database errors, driver messages, usernames or paths over HTTPS.
        return new(cpu,process.WorkingSet64/1048576d,process.HandleCount,
            result.StartsWith("ok · ",StringComparison.OrdinalIgnoreCase)?result:"Check failed",
            _web!=null,_ethernetSharingActive,_trafficMonitor?.IsRunning==true,_trafficMonitor?.WfpLoaded==true,
            _engineSettings.UseNdpi,_engineSettings.LocalDnsEnabled,_allowLan,_web?.Fingerprint);
    }

    private async void Health_Click(object sender, RoutedEventArgs e)
    {
        HealthButton.IsEnabled=false;
        try
        {
            var sample=await ReadHealthAsync();
            var inactive=T("Inactive","غير نشط");
            var active=T("Active","نشط");
            HealthResult.Text=string.Join("\n",new[]{
                $"CPU {sample.Cpu:P1}   ·   RAM {sample.MemoryMiB:F1} MiB   ·   Handles {sample.Handles}",
                $"SQLite {sample.Storage}   ·   HTTPS {(_web==null?inactive:active)}",
                $"ICS {(_ethernetSharingActive?active:inactive)}   ·   Npcap {(_trafficMonitor?.IsRunning==true?active:inactive)}   ·   WFP {(_trafficMonitor?.WfpLoaded==true?active:inactive)}",
                $"nDPI {_trafficMonitor?.ClassifierState??inactive}   ·   DNS {_trafficMonitor?.DnsState??inactive}",
                _trafficMonitor?.EnforcementError ?? _trafficMonitor?.FailureMessage ?? ""});
        }
        catch (Exception ex) { HealthResult.Text=ex.Message; }
        finally { HealthButton.IsEnabled=true; }
    }

    private async void Retention_Click(object sender, RoutedEventArgs e)
    {
        if (_applyingRetention) return;
        if (!int.TryParse(KeepDays.Text,out var days) || days is <0 or >3650)
        { HealthResult.Text=T("Enter 0–3650 days.","أدخل عددًا من ٠ إلى ٣٦٥٠ يومًا."); return; }
        if (days>0 && ThemedMessageDialog.Show(T($"Delete report history older than {days} days now and on each launch? Quota counters stay unchanged.",
            $"هل تريد حذف سجلات التقارير الأقدم من {days} يومًا الآن وعند كل تشغيل؟ لن تتغير عدادات الحصة."),
            "RoutePilot",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        if (_applyingRetention) return;
        _applyingRetention=true;
        try { SaveRetention(days); await ApplyRetentionAsync(days); }
        catch(Exception ex) { HealthResult.Text=ex.Message; }
        finally { _applyingRetention=false; }
    }

    private void SaveRetention(int days)
    {
        if (days is <0 or >3650) throw new ArgumentException();
        var old=_engineSettings.RetentionDays;
        _engineSettings.RetentionDays=days;
        try { WriteSettings(); }
        catch { _engineSettings.RetentionDays=old; throw; }
        finally { KeepDays.Text=_engineSettings.RetentionDays.ToString(System.Globalization.CultureInfo.InvariantCulture); }
    }

    private async Task ApplyRetentionAsync(int days)
    {
        if (!_databaseReady || days is <=0 or >3650) return;
        try
        {
            var count=await Task.Run(()=>_database.PurgeHistory(DateTime.UnixEpoch,DateTime.Today.AddDays(-days),null,false));
            HealthResult.Text=T($"Deleted {count} historical rows.",$"حُذف {count} سجلًا.");
        }
        catch(Exception ex){ HealthResult.Text=ex.Message; }
    }

    private async void DeleteRange_Click(object sender, RoutedEventArgs e)
    {
        var mac=GetReportDeviceFilterMac();
        if (ReportFromDatePicker.SelectedDate is not DateTime from || ReportToDatePicker.SelectedDate is not DateTime to || from>to)
        { ThemedMessageDialog.Show(T("Select both dates.","حدّد تاريخ البداية والنهاية."),"RoutePilot",MessageBoxButton.OK,MessageBoxImage.Information); return; }
        var scope=string.IsNullOrEmpty(mac)?T("All devices","جميع الأجهزة"):mac;
        if (ThemedMessageDialog.Show($"{scope} · {from:d} – {to:d}\n"+T("Delete history across all report types? Other search filters are ignored. A local snapshot will be kept.",
            "حذف السجلات لجميع أنواع التقارير؟ سيُتجاهل نص البحث وستُحفظ نسخة محلية."),
            "RoutePilot",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try { FlushReportUsageBuffer(); await Task.Run(()=>_database.PurgeHistory(from,to.AddDays(1),mac,true)); RefreshReportsData(); }
        catch(Exception ex){ThemedMessageDialog.Show(ex.Message,"RoutePilot",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
}
