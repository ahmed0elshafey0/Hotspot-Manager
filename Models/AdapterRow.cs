namespace HotspotManager.Models;

public sealed class AdapterRow
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string NetworkType { get; set; } = "";
    public string Status { get; set; } = "";
    public string IPv4 { get; set; } = "";
    public string DefaultGatewayIPv4 { get; set; } = "";
    public bool HasDefaultGateway => !string.IsNullOrWhiteSpace(DefaultGatewayIPv4);
    public bool IsBluetooth => Name.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase) ||
        Description.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase);
    public bool DhcpEnabled { get; set; }
    public string TargetLabel => $"{Name} • {IPv4} • {Status}";
    public long ReceivedBytes { get; set; }
    public long SentBytes { get; set; }
    public string ReceivedText => FormatBytes(ReceivedBytes);
    public string SentText => FormatBytes(SentBytes);

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = Math.Max(0, bytes);
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return $"{value:0.##} {units[unit]}";
    }
}
