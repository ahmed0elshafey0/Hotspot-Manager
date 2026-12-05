namespace HotspotManager.Models;

/// <summary>Persisted domain block rule. Resolved IPv4s are cached so a temporary DNS failure does not silently clear a rule.</summary>
public sealed class WebsiteBlockRule
{
    public long Id { get; set; }
    public string Domain { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public string ResolvedIpv4Addresses { get; set; } = string.Empty;
}
