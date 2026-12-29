namespace HotspotManager.Engine;

public enum NotificationKind
{
    Quota,
    DeviceConnection,
    SoftwareUpdate,
    Background
}

public sealed class EngineSettings
{
    // JSON from previous releases can omit these flags. Apply new defaults
    // only to a genuinely new profile, never to an imported or saved one.
    public static EngineSettings NewProfile() => new()
    {
        InterfaceLanguage="en", InterfaceTheme="redwood", StartOnLogon=true,
        StartInTray=false, RestoreRouting=true, FetchSiteIcons=true,
        RecoverIcsGateway=true, CloseToTray=true
    };

    public List<SiteRule> SiteRules { get; set; } = [];
    // A device can remain in the editor even before its first rule is added.
    public Dictionary<string, bool> DeviceBlockGroups { get; set; } = [];

    public bool DeviceBlocksEnabled(string mac) => DeviceBlockGroups.GetValueOrDefault(mac, true);

    public HashSet<string> GlobalDomains(IEnumerable<string> enabledFull, SiteRule[] active)
    {
        // A schedule may add a domain but cannot subtract an independent full block.
        if (!WebsiteFiltersEnabled) return new(StringComparer.OrdinalIgnoreCase);
        return enabledFull.Concat(active.Where(r => !r.Limited && r.Clients.Length == 0)
            .Select(r => r.Domain)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public SiteRule[] ActiveSiteRules(DateTime now)
    {
        if (!WebsiteFiltersEnabled) return [];
        var result = new List<SiteRule>();
        foreach (var rule in SiteRules.Where(r => !r.Limited && r.Domain != "*" && r.Active(now)))
        {
            if (rule.Days != 0 || rule.Clients.Length == 0)
                result.Add(rule);
            else
            {
                var clients = rule.Clients.Where(DeviceBlocksEnabled).ToArray();
                if (clients.Length > 0) result.Add(rule with { Clients = clients });
            }
        }
        return result.ToArray();
    }

    public int RetentionDays { get; set; }
    public DashboardAccount[] WebAccounts { get; set; } = [];
    public int IdleMinutes { get; set; } = 10;
    public int MaxSessionHours { get; set; } = 12;
    public bool AllowRememberMe { get; set; } = true;
    public bool RenewSession { get; set; } = true;
    public bool LogoutOnIdle { get; set; } = true;
    public int WebPort { get; set; } = 8443;
    public string? WebAddress { get; set; }
    public string? WebCredential { get; set; }
    public string InterfaceTheme { get; set; } = "redwood";
    public string InterfaceLanguage { get; set; } = "en";
    public bool WifiCompatibility { get; set; }
    public string Ssid { get; set; } = "XLR";
    public string? ProtectedPassword { get; set; }
    public string? TargetAdapterId { get; set; }
    public string? GatewayAddress { get; set; }
    public bool EthernetMode { get; set; }
    public bool StartOnLogon { get; set; } = false;
    public bool StartInTray { get; set; } = false;
    public bool FetchSiteIcons { get; set; }
    public bool RecoverIcsGateway { get; set; }
    public bool RestoreRouting { get; set; } = true;
    public bool CloseToTray { get; set; } = true;
    public bool ResumeSharing { get; set; }
    public bool WebsiteFiltersEnabled { get; set; } = true;
    public bool ReduceQuicDiscovery { get; set; }
    public bool LimitEncryptedDns { get; set; }
    public bool BlockAdultSites { get; set; }
    public bool LocalDnsEnabled { get; set; }
    public bool UseNdpi { get; set; } = true;
    public bool NotificationsEnabled { get; set; } = true;
    public bool QuotaNotificationsEnabled { get; set; } = true;
    public bool ConnectionNotificationsEnabled { get; set; } = true;
    public bool UpdateNotificationsEnabled { get; set; } = true;
    public bool BackgroundNotificationsEnabled { get; set; } = true;

    public bool AllowsNotification(NotificationKind kind) => NotificationsEnabled && (kind switch
    {
        NotificationKind.Quota => QuotaNotificationsEnabled,
        NotificationKind.DeviceConnection => ConnectionNotificationsEnabled,
        NotificationKind.SoftwareUpdate => UpdateNotificationsEnabled,
        NotificationKind.Background => BackgroundNotificationsEnabled,
        _ => false
    });
    public string? PrimaryDns { get; set; } = "1.1.1.1";
    public string? SecondaryDns { get; set; } = "1.0.0.1";
    public string? InternetAdapterId { get; set; }
    public long TotalSessionQuotaBytes { get; set; }
    public bool TotalQuotaEnabled { get; set; }
}
