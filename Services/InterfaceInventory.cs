using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace HotspotManager.Services;

internal sealed record InterfaceInventory(string Id,string Name,string Type,string Mac,string IPv4,string IPv6,
    string Gateway,string Dns,string State,long LinkMbps,long Received,long Sent,bool? Dhcp)
{
    internal static List<InterfaceInventory> Read()
    {
        var result=new List<InterfaceInventory>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces().OrderBy(n=>n.Name))
        {
            try
            {
                var props=nic.GetIPProperties();
                var stats=nic.GetIPStatistics();
                var v4=props.UnicastAddresses.Where(a=>a.Address.AddressFamily==AddressFamily.InterNetwork);
                var v6=props.UnicastAddresses.Where(a=>a.Address.AddressFamily==AddressFamily.InterNetworkV6);
                result.Add(new(nic.Id,nic.Name,nic.NetworkInterfaceType.ToString(),string.Join(":",nic.GetPhysicalAddress().GetAddressBytes().Select(b=>b.ToString("X2"))),
                    string.Join(", ",v4.Select(a=>$"{a.Address} / {a.IPv4Mask}")),string.Join(", ",v6.Select(a=>$"{a.Address}/{a.PrefixLength}")),
                    string.Join(", ",props.GatewayAddresses.Select(g=>g.Address)),string.Join(", ",props.DnsAddresses),
                    nic.OperationalStatus.ToString(),nic.Speed/1000000,stats.BytesReceived,stats.BytesSent,
                    nic.Supports(NetworkInterfaceComponent.IPv4)?props.GetIPv4Properties().IsDhcpEnabled:null));
            }
            catch (Exception ex) when (ex is NetworkInformationException or NotSupportedException or InvalidOperationException)
            {
                result.Add(new(nic.Id,nic.Name,nic.NetworkInterfaceType.ToString(),"","","","","",nic.OperationalStatus.ToString(),0,0,0,null));
            }
        }
        return result;
    }
}
