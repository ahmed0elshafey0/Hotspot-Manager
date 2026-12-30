using System.Buffers.Binary;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace HotspotManager.Engine;

internal static class AdapterNeighbors
{
    [DllImport("iphlpapi.dll")]
    private static extern uint GetIpNetTable([Out] byte[] table, ref int size, bool sort);

    internal static IEnumerable<(string Mac, string Ip)> Read(int index, (IPAddress Address, int Prefix)[] addresses)
    {
        // MIB_IPNETTABLE consists of a DWORD count followed by 24-byte MIB_IPNETROWs.
        var size = 4096;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var table = new byte[size];
            var error = GetIpNetTable(table, ref size, false);
            if (error == 122) continue; // Table grew during a refresh.
            if (error == 232) return [];
            if (error != 0) throw new Win32Exception((int)error);
            return Parse(table, index, addresses);
        }
        throw new Win32Exception(122);
    }

    internal static IEnumerable<(string Mac, string Ip)> Parse(byte[] table, int index, (IPAddress Address, int Prefix)[] addresses)
    {
        if (table.Length < 4 || index <= 0) yield break;
        var count = Math.Min(BitConverter.ToInt32(table, 0), (table.Length - 4) / 24);
        for (int i = 0; i < count; i++)
        {
            var offset = 4 + i * 24;
            if (BitConverter.ToInt32(table, offset) != index || BitConverter.ToInt32(table, offset+4) != 6 ||
                BitConverter.ToInt32(table, offset+20) is not (3 or 4) || (table[offset+8] & 1) != 0) continue;
            var ip = new IPAddress(table.AsSpan(offset+16,4));
            if (addresses.Any(a => a.Address.Equals(ip)) || !addresses.Any(a => SameSubnet(ip, a.Address, a.Prefix))) continue;
            var mac = BitConverter.ToString(table, offset+8, 6).Replace('-', ':');
            if (mac != "00:00:00:00:00:00") yield return (mac, ip.ToString());
        }
    }

    private static bool SameSubnet(IPAddress ip, IPAddress local, int prefix)
    {
        if (local.AddressFamily != AddressFamily.InterNetwork || prefix is < 1 or > 31) return false;
        var mask = uint.MaxValue << (32-prefix);
        var network = BinaryPrimitives.ReadUInt32BigEndian(local.GetAddressBytes()) & mask;
        var value = BinaryPrimitives.ReadUInt32BigEndian(ip.GetAddressBytes());
        return (value & mask) == network && (prefix == 31 || (value != network && value != (network | ~mask)));
    }
}
