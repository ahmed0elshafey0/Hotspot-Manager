namespace HotspotManager.Engine;

/// <summary>A measured traffic delta for one client. BytesReceived means client download; BytesSent means client upload.</summary>
public sealed record TrafficSample(
    string DeviceKey,
    string IpAddress,
    string MacAddress,
    long BytesReceived,
    long BytesSent,
    DateTimeOffset Timestamp,
    double IntervalSeconds = 2.0)
{
    // Only for the speed readout. Each calendar slice is still charged once.
    internal (long Down, long Up)? IntervalBytes { get; init; }
}
