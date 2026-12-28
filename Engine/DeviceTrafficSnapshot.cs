namespace HotspotManager.Engine;

public sealed class DeviceTrafficSnapshot
{
    public string DeviceKey { get; init; } = "";
    public string IpAddress { get; set; } = "";
    public string MacAddress { get; set; } = "";
    public long SessionReceivedBytes { get; set; }
    public long SessionSentBytes { get; set; }
    public long LifetimeReceivedBytes { get; set; }
    public long LifetimeSentBytes { get; set; }
    public long QuotaBytes { get; set; }
    /// <summary>Usage consumed in the currently configured quota cycle (session/day/week/month).</summary>
    public long QuotaUsedBytes { get; set; }
    /// <summary>True after the quota usage counter has been initialized from saved cycle state.</summary>
    public bool QuotaUsageInitialized { get; set; }
    public bool QuotaEnabled { get; set; }
    /// <summary>Maximum download speed in decimal Mbps; zero means unlimited.</summary>
    public double DownloadLimitMbps { get; set; }
    /// <summary>Maximum upload speed in decimal Mbps; zero means unlimited.</summary>
    public double UploadLimitMbps { get; set; }
    /// <summary>Manually configured policy. Quota enforcement is separate and does not overwrite this preference.</summary>
    public bool InternetEnabled { get; set; }
    public double DownloadKbps { get; set; }
    public double UploadKbps { get; set; }

    public long SessionTotalBytes => SaturatingAdd(SessionReceivedBytes, SessionSentBytes);
    public long LifetimeTotalBytes => SaturatingAdd(LifetimeReceivedBytes, LifetimeSentBytes);
    public int? QuotaPercent => !QuotaEnabled || QuotaBytes <= 0
        ? null
        : (int)(100m * Math.Clamp(QuotaUsedBytes, 0L, QuotaBytes) / QuotaBytes);

    public bool QuotaExceeded => QuotaEnabled && QuotaBytes > 0 && QuotaUsedBytes >= QuotaBytes;

    private static long SaturatingAdd(long a, long b) => a > long.MaxValue - b ? long.MaxValue : a + b;
}
