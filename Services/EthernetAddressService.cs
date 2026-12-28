using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using HotspotManager.Models;

namespace HotspotManager.Services;

internal static class EthernetAddressService
{
    internal static string NetworkPrefix(IPAddress address, int length, IEnumerable<(IPAddress Address, int Length)> others)
    {
        if (length is < 1 or > 30 || address.AddressFamily != AddressFamily.InterNetwork ||
            address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
            throw new InvalidOperationException("Configure a static Ethernet IPv4 address and subnet mask.");

        static uint Number(IPAddress ip) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(ip.GetAddressBytes());
        var value = Number(address);
        var mask = uint.MaxValue << (32 - length);
        var network = value & mask;
        if (value == network || value == (network | ~mask))
            throw new InvalidOperationException("The Ethernet gateway must be a usable host address.");
        foreach (var other in others)
        {
            var bits = Math.Min(length, other.Length);
            if (bits == 0 || ((value ^ Number(other.Address)) >> (32 - bits)) == 0)
                throw new InvalidOperationException($"Ethernet {address}/{length} overlaps {other.Address}/{other.Length}. Use a separate subnet for the Internet source.");
        }
        var bytes = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes, network);
        return $"{new IPAddress(bytes)}/{length}";
    }

    internal static IPAddress ParseGateway(string text)
    {
        text = text.Trim();
        if (!IPAddress.TryParse(text, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork ||
            ip.ToString() != text || ip.GetAddressBytes()[0] is 0 or 127 or >= 224 ||
            text.StartsWith("169.254.", StringComparison.Ordinal))
            throw new InvalidOperationException("Enter a full IPv4 address, for example 192.168.1.160.");
        return ip;
    }

    internal sealed record LanPlan(int Index, IPAddress Address, int Prefix, bool NeedsChange)
    {
        // A fresh ICS start can replace even an already-correct address with the Windows default.
        internal bool RequiresConfiguration(bool alreadyActive) => !alreadyActive || NeedsChange;
    }

    internal static LanPlan Plan(AdapterRow source, AdapterRow target, string text)
    {
        var ip = ParseGateway(text);
        var live = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up).ToArray();
        var output = live.SingleOrDefault(n => Guid.Parse(n.Id) == Guid.Parse(target.Id))
            ?? throw new InvalidOperationException($"Connect {target.Name} and refresh the adapters.");
        if (target.IsBluetooth || Guid.Parse(source.Id) == Guid.Parse(output.Id) ||
            !live.Any(n => Guid.Parse(n.Id) == Guid.Parse(source.Id)))
            throw new InvalidOperationException("Choose separate, connected Internet and Ethernet adapters.");
        var props = output.GetIPProperties();
        var v4 = props.GetIPv4Properties();
        var addresses = props.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).ToArray();
        var routes = props.GatewayAddresses.Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork &&
            !g.Address.Equals(IPAddress.Any)).ToArray();
        if (addresses.Length > 1 || routes.Length > 1)
            throw new InvalidOperationException($"Multiple IPv4 addresses or gateways on {target.Name}. Review them in Windows before continuing.");
        var current = addresses.SingleOrDefault();
        var prefix = current == null || current.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal)
            ? 24 : current.PrefixLength;
        NetworkPrefix(ip, prefix, live.Where(n => n != output && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => (a.Address, a.PrefixLength)));
        return new(v4.Index, ip, prefix, v4.IsDhcpEnabled || routes.Length != 0 || !ip.Equals(current?.Address));
    }

    internal static async Task ConfigureAsync(AdapterRow source, AdapterRow target, LanPlan expected)
    {
        var now = Plan(source, target, expected.Address.ToString());
        if (now.Index != expected.Index || (now.Prefix != expected.Prefix && now.Prefix != 24))
            throw new InvalidOperationException("Ethernet configuration changed. Refresh and retry.");
        if (!now.NeedsChange && now.Prefix == expected.Prefix) return;
        now = expected;
        var mask = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(mask, uint.MaxValue << (32 - now.Prefix));
        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "netsh.exe"),
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in new[] { "interface", "ipv4", "set", "address", $"name={now.Index}",
            "source=static", $"address={now.Address}", $"mask={new IPAddress(mask)}", "gateway=none", "store=persistent" })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start netsh.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Could not set IPv4 on {target.Name}. {await stdout} {await stderr}");
        for (int attempt = 0; attempt < 24; attempt++)
        {
            await Task.Delay(350);
            var nic = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => Guid.Parse(n.Id) == Guid.Parse(target.Id));
            if (nic == null) continue;
            var props = nic.GetIPProperties();
            var configured = props.UnicastAddresses.FirstOrDefault(a => a.Address.Equals(now.Address));
            if (configured?.DuplicateAddressDetectionState == DuplicateAddressDetectionState.Duplicate)
                throw new InvalidOperationException($"{now.Address} is already in use. Choose a free address on {target.Name}.");
            if (configured?.DuplicateAddressDetectionState == DuplicateAddressDetectionState.Preferred &&
                configured.PrefixLength == now.Prefix && !props.GetIPv4Properties().IsDhcpEnabled &&
                !props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                return;
        }
        throw new InvalidOperationException($"Windows did not confirm {now.Address}/{now.Prefix} on {target.Name}. Check for duplicate addresses and refresh.");
    }

    internal static bool IsCandidate(AdapterRow target) =>
        !target.IsBluetooth && target.Status == "Up" && !target.DhcpEnabled && !target.HasDefaultGateway &&
        IPAddress.TryParse(target.IPv4, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork &&
        !IPAddress.IsLoopback(ip) && !ip.Equals(IPAddress.Any) && ip.GetAddressBytes()[0] < 224 &&
        !target.IPv4.StartsWith("169.254.", StringComparison.Ordinal);

    internal static void CheckFixedAddress(LanPlan expected, LanPlan actual)
    {
        if (actual.Index != expected.Index || !actual.Address.Equals(expected.Address) ||
            actual.Prefix != expected.Prefix || actual.NeedsChange)
            throw new InvalidOperationException($"Windows did not keep {expected.Address}/{expected.Prefix}. Check the Ethernet adapter and DHCP settings.");
    }

}
