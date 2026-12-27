namespace HotspotManager.Engine;

public sealed class EngineSettings
{
    public string Ssid { get; set; } = "XLR";
    public string? ProtectedPassword { get; set; }
    public string? TargetAdapterId { get; set; }
    public bool StaticGatewayMode { get; set; }
    public string? GatewayAddress { get; set; }
    public bool EthernetMode { get; set; }
    public bool ResumeSharing { get; set; }
    public bool WebsiteFiltersEnabled { get; set; } = true;
    public string? PrimaryDns { get; set; } = "1.1.1.1";
    public string? SecondaryDns { get; set; } = "1.0.0.1";
    public string? InternetAdapterId { get; set; }
    public long TotalSessionQuotaBytes { get; set; }
    public bool TotalQuotaEnabled { get; set; }
}
