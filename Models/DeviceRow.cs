using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Collections.ObjectModel;
using System.Globalization;

namespace HotspotManager.Models;

public sealed class DeviceRow : INotifyPropertyChanged
{
    // DeviceType is the display name used by both device tables. A saved user alias
    // takes precedence over the last name reported by Windows.
    private string _deviceType = "Unknown";
    public string DeviceType { get => _deviceType; set => Set(ref _deviceType, value); }
    private string _userAlias = "";
    public string UserAlias { get => _userAlias; set => Set(ref _userAlias, value); }
    private string _detectedName = "";
    public string DetectedName { get => _detectedName; set => Set(ref _detectedName, value); }
    private string _ipAddress = "—";
    public string IpAddress { get => _ipAddress; set => Set(ref _ipAddress, value); }
    private string _macAddress = "";
    public string MacAddress { get => _macAddress; set => Set(ref _macAddress, value); }
    private bool _isOnline;
    public bool IsOnline { get => _isOnline; set => Set(ref _isOnline, value); }
    public string StatusText => IsOnline ? "CONNECTED" : "NOT CONNECTED";
    private string _firstSeenUtc = "";
    public string FirstSeenUtc { get => _firstSeenUtc; set => Set(ref _firstSeenUtc, value); }
    private string _lastSeenUtc = "";
    public string LastSeenUtc { get => _lastSeenUtc; set => Set(ref _lastSeenUtc, value); }
    private int _connectionCount;
    public int ConnectionCount { get => _connectionCount; set => Set(ref _connectionCount, value); }
    public string FirstSeenText => FormatTimestamp(FirstSeenUtc);
    public string LastSeenText => FormatTimestamp(LastSeenUtc);
    private string _speedText = "—";
    public string SpeedText { get => _speedText; set => Set(ref _speedText, value); }
    public ObservableCollection<double> SpeedHistory { get; } = new();
    private long _monthlyBytes;
    public long MonthlyBytes { get => _monthlyBytes; set => Set(ref _monthlyBytes, value); }
    private string _monthlyUsageText = "0 MB";
    public string MonthlyUsageText { get => _monthlyUsageText; set => Set(ref _monthlyUsageText, value); }
    private string _usageText = "—";
    public string UsageText { get => _usageText; set => Set(ref _usageText, value); }
    private string _totalUsageText = "0 MB";
    public string TotalUsageText { get => _totalUsageText; set => Set(ref _totalUsageText, value); }
    private string _downloadTotalText = "0 MB";
    public string DownloadTotalText { get => _downloadTotalText; set => Set(ref _downloadTotalText, value); }
    private string _uploadTotalText = "0 MB";
    public string UploadTotalText { get => _uploadTotalText; set => Set(ref _uploadTotalText, value); }
    private bool _internetEnabled;
    public bool InternetEnabled { get => _internetEnabled; set => Set(ref _internetEnabled, value); }
    private bool _canControlInternet;
    public bool CanControlInternet { get => _canControlInternet; set => Set(ref _canControlInternet, value); }
    private bool _quotaExceeded;
    public bool QuotaExceeded { get => _quotaExceeded; set => Set(ref _quotaExceeded, value); }
    private string _quotaText = "Not set";
    public string QuotaText { get => _quotaText; set => Set(ref _quotaText, value); }
    private bool _usesGroupQuota;
    public bool UsesGroupQuota { get => _usesGroupQuota; set => Set(ref _usesGroupQuota, value); }
    private int? _quotaPercent;
    public int? QuotaPercent
    {
        get => _quotaPercent;
        set
        {
            if (value == _quotaPercent) return;
            Set(ref _quotaPercent, value);
            PropertyChanged?.Invoke(this, new(nameof(QuotaBand)));
        }
    }
    public string QuotaBand => QuotaPercent switch
    {
        null => "None",
        >= 80 => "High",
        >= 50 => "Medium",
        _ => "Low"
    };

    public bool MatchesSearch(string term) => term.Length == 0 ||
        DeviceType.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        IpAddress.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        MacAddress.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        DetectedName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        UserAlias.Contains(term, StringComparison.OrdinalIgnoreCase);

    private double _downloadLimitMbps;
    public double DownloadLimitMbps { get => _downloadLimitMbps; set => Set(ref _downloadLimitMbps, value); }
    private double _uploadLimitMbps;
    public double UploadLimitMbps { get => _uploadLimitMbps; set => Set(ref _uploadLimitMbps, value); }
    public string BandwidthLimitText => DownloadLimitMbps <= 0 && UploadLimitMbps <= 0
        ? "Unlimited"
        : $"↓ {(DownloadLimitMbps <= 0 ? "∞" : DownloadLimitMbps.ToString("0.##", CultureInfo.CurrentCulture) + " Mbps")} / ↑ {(UploadLimitMbps <= 0 ? "∞" : UploadLimitMbps.ToString("0.##", CultureInfo.CurrentCulture) + " Mbps")}";

    public bool CanToggleInternet => CanControlInternet && !QuotaExceeded;
    public bool IsUnknown => UnknownName(DeviceType);
    public static bool UnknownName(string name) => string.IsNullOrWhiteSpace(name) || name == "—" ||
        name.Trim().Equals("Unknown", StringComparison.OrdinalIgnoreCase) ||
        name.Trim().Equals("Unknown device", StringComparison.OrdinalIgnoreCase);
    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new(name));
        var dependent = name switch
        {
            nameof(CanControlInternet) or nameof(QuotaExceeded) => nameof(CanToggleInternet),
            nameof(DeviceType) => nameof(IsUnknown),
            nameof(IsOnline) => nameof(StatusText),
            nameof(FirstSeenUtc) => nameof(FirstSeenText),
            nameof(LastSeenUtc) => nameof(LastSeenText),
            nameof(DownloadLimitMbps) or nameof(UploadLimitMbps) => nameof(BandwidthLimitText),
            _ => null
        };
        if (dependent != null) PropertyChanged?.Invoke(this, new(dependent));
    }

    public void UpdateFrom(DeviceRow source)
    {
        DeviceType = source.DeviceType;
        UserAlias = source.UserAlias;
        DetectedName = source.DetectedName;
        IpAddress = source.IpAddress;
        IsOnline = source.IsOnline;
        FirstSeenUtc = source.FirstSeenUtc;
        LastSeenUtc = source.LastSeenUtc;
        ConnectionCount = source.ConnectionCount;
        SpeedText = source.SpeedText;
        MonthlyBytes = source.MonthlyBytes;
        MonthlyUsageText = source.MonthlyUsageText;
        UsageText = source.UsageText;
        TotalUsageText = source.TotalUsageText;
        DownloadTotalText = source.DownloadTotalText;
        UploadTotalText = source.UploadTotalText;
        InternetEnabled = source.InternetEnabled;
        CanControlInternet = source.CanControlInternet;
        QuotaExceeded = source.QuotaExceeded;
        QuotaText = source.QuotaText;
        UsesGroupQuota = source.UsesGroupQuota;
        QuotaPercent = source.QuotaPercent;
        DownloadLimitMbps = source.DownloadLimitMbps;
        UploadLimitMbps = source.UploadLimitMbps;
    }

    private static string FormatTimestamp(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Never";
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            return value;
        return parsed.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);
    }
}
