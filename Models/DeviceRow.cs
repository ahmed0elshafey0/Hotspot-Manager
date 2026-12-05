using System.Collections.ObjectModel;
using System.Globalization;

namespace HotspotManager.Models;

public sealed class DeviceRow
{
    // DeviceType is the display name used by both device tables. A saved user alias
    // takes precedence over the last name reported by Windows.
    public string DeviceType { get; set; } = "Unknown";
    public string UserAlias { get; set; } = "";
    public string DetectedName { get; set; } = "";
    public string IpAddress { get; set; } = "—";
    public string MacAddress { get; set; } = "";
    public bool IsOnline { get; set; }
    public string StatusText => IsOnline ? "CONNECTED" : "NOT CONNECTED";
    public string FirstSeenUtc { get; set; } = "";
    public string LastSeenUtc { get; set; } = "";
    public int ConnectionCount { get; set; }
    public string FirstSeenText => FormatTimestamp(FirstSeenUtc);
    public string LastSeenText => FormatTimestamp(LastSeenUtc);
    public string SpeedText { get; set; } = "—";
    public ObservableCollection<double> SpeedHistory { get; } = new();
    public string UsageText { get; set; } = "—";
    public string TotalUsageText { get; set; } = "0 MB";
    public string DownloadTotalText { get; set; } = "0 MB";
    public string UploadTotalText { get; set; } = "0 MB";
    public bool InternetEnabled { get; set; } = true;
    public bool CanControlInternet { get; set; }
    public bool QuotaExceeded { get; set; }
    public string QuotaText { get; set; } = "Not set";
    public double DownloadLimitMbps { get; set; }
    public double UploadLimitMbps { get; set; }
    public string BandwidthLimitText => DownloadLimitMbps <= 0 && UploadLimitMbps <= 0
        ? "Unlimited"
        : $"↓ {(DownloadLimitMbps <= 0 ? "∞" : DownloadLimitMbps.ToString("0.##", CultureInfo.CurrentCulture) + " Mbps")} / ↑ {(UploadLimitMbps <= 0 ? "∞" : UploadLimitMbps.ToString("0.##", CultureInfo.CurrentCulture) + " Mbps")}";

    private static string FormatTimestamp(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Never";
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            return value;
        return parsed.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);
    }
}
