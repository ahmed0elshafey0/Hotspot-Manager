namespace HotspotManager.Engine;

public sealed class EngineSettings
{
    public string Ssid { get; set; } = "XLR";
    public string Password { get; set; } = "20012001";
    public string? PrimaryDns { get; set; } = "1.1.1.1";
    public string? SecondaryDns { get; set; } = "1.0.0.1";
    public string? InternetAdapterId { get; set; }
    public long TotalSessionQuotaBytes { get; set; }
    public bool TotalQuotaEnabled { get; set; }
}
