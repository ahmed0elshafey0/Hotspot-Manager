using System.Net;
using System.Net.Sockets;

namespace HotspotManager.Engine;

internal enum NetworkCondition { Offline, MonitoringFailed, SourceDown, TargetDown, GatewayUnreachable, DnsError, InternetDown, Online, Unknown }
internal sealed record HealthSample(bool Active,bool Meter,bool? SourceUp,bool? TargetUp,bool? Internet,
    bool? Dns=null,bool? Gateway=null)
{
    public NetworkCondition Condition => this switch {
        { Active:false } => NetworkCondition.Offline,
        { SourceUp:false } => NetworkCondition.SourceDown,
        { TargetUp:false } => NetworkCondition.TargetDown,
        { Meter:false } => NetworkCondition.MonitoringFailed,
        { Internet:false,Gateway:false } => NetworkCondition.GatewayUnreachable,
        { Dns:false } => NetworkCondition.DnsError,
        { Internet:false } => NetworkCondition.InternetDown,
        { Internet:true } => NetworkCondition.Online,
        _ => NetworkCondition.Unknown
    };
}

internal static class NetworkHealth
{
    public static string[] Conflicts(IEnumerable<(string Mac,string Ip)> addresses) =>
        addresses.Where(a=>IPAddress.TryParse(a.Ip,out var ip) && ip.AddressFamily==AddressFamily.InterNetwork &&
                !ip.Equals(IPAddress.Any) && !IPAddress.IsLoopback(ip) && ip.GetAddressBytes()[0]<224)
            .GroupBy(a=>IPAddress.Parse(a.Ip)).Where(g=>g.Select(a=>a.Mac).Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any())
            .Select(g=>g.Key.ToString()).Order().ToArray();

    public static (double? Average,double? Jitter,double? Loss) Statistics(IReadOnlyList<long?> times)
    {
        var valid=times.OfType<long>().ToArray();
        double? jitter=valid.Length>1 ? valid.Zip(valid.Skip(1),(a,b)=>Math.Abs((double)b-a)).Average() : null;
        return (valid.Length==0?null:valid.Average(),jitter,times.Count==0?null:100d*(times.Count-valid.Length)/times.Count);
    }
}
