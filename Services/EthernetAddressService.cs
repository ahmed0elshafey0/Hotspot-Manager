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
        internal bool OnlyWindowsDefault { get; init; }
        internal bool RequiresConfiguration(bool alreadyActive) => !alreadyActive || NeedsChange;
    }

    internal sealed record AddressEntry(IPAddress Address, int Prefix, bool AutomaticLinkLocal = false);
    private static readonly IPAddress WindowsGateway = IPAddress.Parse("192.168.137.1");

    internal static bool CanRecover(bool enabled, LanPlan expected, LanPlan current) =>
        enabled && current.NeedsChange && current.OnlyWindowsDefault && current.Index == expected.Index &&
        current.Address.Equals(expected.Address) && !expected.Address.Equals(WindowsGateway) && current.Prefix == 24;

    internal static LanPlan Inspect(string name, int index, IPAddress requested, bool dhcp,
        IEnumerable<AddressEntry> addresses, IEnumerable<IPAddress> gateways)
    {
        var entries = addresses.Where(a => !a.AutomaticLinkLocal).Distinct().ToArray();
        var routes = gateways.Where(ip => !ip.Equals(IPAddress.Any)).Distinct().ToArray();
        var current = entries.FirstOrDefault(a => a.Address.Equals(requested));
        var extra = entries.Where(a => a != current).ToArray();
        // ICS may publish its own /24 alongside the requested static IP. Never
        // run netsh set address on an interface carrying multiple real aliases.
        var keep = current != null && !dhcp && routes.Length == 0;
        if (routes.Length > 1 || entries.Length > 1 &&
            (!keep || extra.Any(a => !a.Address.Equals(WindowsGateway) || a.Prefix != 24)))
        {
            var ips = string.Join(", ", entries.Select(a => $"{a.Address}/{a.Prefix}"));
            var nextHops = string.Join(", ", routes.Select(a => a.ToString()));
            throw new InvalidOperationException($"Check {name} in Windows. IPv4 [{ips}], default gateways [{nextHops}]. RoutePilot will not overwrite multiple addresses or routes.");
        }
        var prefix = (current ?? entries.FirstOrDefault())?.Prefix ?? 24;
        return new(index, requested, prefix, !keep)
        {
            OnlyWindowsDefault = !dhcp && routes.Length == 0 && entries.Length == 1 &&
                entries[0].Address.Equals(WindowsGateway) && entries[0].Prefix == 24
        };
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
        var requested = addresses.FirstOrDefault(a => a.Address.Equals(ip));
        if (requested?.DuplicateAddressDetectionState == DuplicateAddressDetectionState.Duplicate)
            throw new InvalidOperationException($"{ip} is already in use. Choose a free address on {target.Name}.");
        if (requested != null && requested.DuplicateAddressDetectionState != DuplicateAddressDetectionState.Preferred)
            throw new InvalidOperationException($"Windows is still verifying {ip} on {target.Name}.");
        var plan = Inspect(target.Name, v4.Index, ip, v4.IsDhcpEnabled,
            addresses.Select(a => new AddressEntry(a.Address, a.PrefixLength,
                a.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal) && a.PrefixOrigin != PrefixOrigin.Manual)),
            props.GatewayAddresses.Select(g => g.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork));
        NetworkPrefix(ip, plan.Prefix, live.Where(n => n != output && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => (a.Address, a.PrefixLength)));
        return plan;
    }

    internal static async Task<LanPlan> WaitForPlanAsync(Func<LanPlan> read, Func<int, Task> delay)
    {
        // During the ICS rebind addresses and routes can appear in separate snapshots.
        for (int attempt = 0; ; attempt++)
        {
            try { return read(); }
            catch (Exception ex) when (attempt < 12 && ex is InvalidOperationException or NetworkInformationException)
            {
                await delay(350);
            }
        }
    }

    internal static async Task ConfigureAsync(AdapterRow source, AdapterRow target, LanPlan expected, Func<bool> routeStillValid, bool recovery = false)
    {
        var now = await WaitForPlanAsync(() => Plan(source, target, expected.Address.ToString()), Task.Delay);
        if (!routeStillValid()) throw new InvalidOperationException("Windows sharing changed. Refresh and retry.");
        if (now.Index != expected.Index || (now.Prefix != expected.Prefix && now.Prefix != 24))
            throw new InvalidOperationException("Ethernet configuration changed. Refresh and retry.");
        if (!now.NeedsChange)
        {
            CheckFixedAddress(expected, now);
            return;
        }
        if (recovery && !CanRecover(true, expected, now))
            throw new InvalidOperationException("Gateway recovery cancelled because the interface changed.");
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
