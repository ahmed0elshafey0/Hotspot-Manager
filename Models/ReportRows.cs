namespace HotspotManager.Models;

public sealed class ConnectionSessionReportRow
{
    public long Id { get; set; }
    public string DeviceName { get; set; } = "";
    public string MacAddress { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public string Started { get; set; } = "";
    public string Ended { get; set; } = "";
    public string Duration { get; set; } = "";
    public string Download { get; set; } = "";
    public string Upload { get; set; } = "";
    public string Total { get; set; } = "";
    public string Result { get; set; } = "";
}

public sealed class EventReportRow
{
    public long Id { get; set; }
    public string Timestamp { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public string MacAddress { get; set; } = "";
    public string EventType { get; set; } = "";
    public string Details { get; set; } = "";
}

public sealed class SiteVisitReportRow
{
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTime RequestedUtc { get; set; }
    public long Id { get; set; }
    public string Timestamp { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public string MacAddress { get; set; } = "";
    public string Domain { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public string Outcome { get; set; } = "Observed";
    public string DetectionMethod { get; set; } = "DNS query (best effort)";
}

public sealed class QuotaAlertReportRow
{
    public long Id { get; set; }
    public string Timestamp { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public string MacAddress { get; set; } = "";
    public string Period { get; set; } = "";
    public string Level { get; set; } = "";
    public string Used { get; set; } = "";
    public string Limit { get; set; } = "";
    public string Message { get; set; } = "";
}

public sealed class UsageByDeviceReportRow
{
    public string DeviceName { get; set; } = "";
    public string MacAddress { get; set; } = "";
    public string Download { get; set; } = "";
    public string Upload { get; set; } = "";
    public string Total { get; set; } = "";
    public long TotalBytes { get; set; }
}

public sealed class HourlyUsageReportRow
{
    public DateTime HourLocal { get; set; }
    public string HourLabel { get; set; } = "";
    public long DownloadBytes { get; set; }
    public long UploadBytes { get; set; }
    public long TotalBytes => DownloadBytes + UploadBytes;
}


public sealed class TopDomainReportRow
{
    public string Domain { get; set; } = "";
    public long QueryCount { get; set; }
    public int DeviceCount { get; set; }
    public string LastSeen { get; set; } = "";
}
