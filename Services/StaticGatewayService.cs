using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using HotspotManager.Models;

namespace HotspotManager.Services;

internal sealed class StaticGatewayService
{
    private Process? _worker;
    private Task<string>? _errors;
    public string? Gateway { get; private set; }
    public bool Active => _worker != null;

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

    internal sealed record LanPlan(int Index, IPAddress Address, int Prefix, bool NeedsChange);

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
        if (now.Index != expected.Index || now.Prefix != expected.Prefix)
            throw new InvalidOperationException("Ethernet configuration changed. Refresh and retry.");
        if (!now.NeedsChange) return;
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

    internal static (int LanIndex, int WanIndex, string Prefix) ValidateAdapters(AdapterRow source, AdapterRow target)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("WinNAT requires Windows.");
        if (!IsCandidate(target))
            throw new InvalidOperationException($"Check {target.Name} ({target.IPv4}). Connect Ethernet, set a static IPv4 address such as 192.168.1.160/24, leave the default gateway blank and click Refresh.");
        var adapters = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up).ToList();
        NetworkInterface Find(AdapterRow row) => adapters.SingleOrDefault(n => Guid.Parse(n.Id) == Guid.Parse(row.Id))
            ?? throw new InvalidOperationException($"Refresh adapters and reconnect {row.Name}.");
        var input = Find(source);
        var output = Find(target);
        var lan = output.GetIPProperties();
        var addresses = lan.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).ToArray();
        if (addresses.Length != 1 || addresses[0].Address.ToString() != target.IPv4 || lan.GetIPv4Properties().IsDhcpEnabled)
            throw new InvalidOperationException("Set one static IPv4 address on Ethernet (for example 192.168.1.160/24), then refresh adapters.");
        if (lan.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
            throw new InvalidOperationException("Leave the Ethernet default gateway blank on this PC. Keep the default gateway on the Internet source.");
        var prefix = NetworkPrefix(addresses[0].Address, addresses[0].PrefixLength, adapters
            .Where(n => n != output && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => (a.Address, a.PrefixLength)));

        return (lan.GetIPv4Properties().Index, input.GetIPProperties().GetIPv4Properties().Index, prefix);
    }

    // Probe only the NAT provider. A route conflict or access denial must not select ICS.
    internal static bool InterpretProbe(int code, string details) => code switch
    {
        0 => true,
        42 => false,
        _ => throw new InvalidOperationException("Get-NetNat failed. " + details.Trim())
    };

    internal static async Task<bool> HasNatProviderAsync()
    {
        const string probe = """
            $ErrorActionPreference = 'Stop'
            if (-not (Get-Command Get-NetNat -ErrorAction SilentlyContinue)) { exit 42 }
            try {
                if (@(Get-NetNat).Count) { throw 'Windows already has a NAT. Review Get-NetNat before starting another.' }
                exit 0
            } catch {
                if ($_.Exception.StatusCode -eq 'InvalidClass' -or
                    $_.FullyQualifiedErrorId -match '80041010|InvalidClass' -or
                    $_.Exception.Message.Trim() -eq 'Invalid class') { exit 42 }
                [Console]::Error.WriteLine($_.Exception.Message)
                exit 1
            }
            """;
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments = "-NoLogo -NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(probe)),
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true
        }) ?? throw new InvalidOperationException("Cannot check WinNAT.");
        var errors = process.StandardError.ReadToEndAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { await process.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill();
            throw new TimeoutException("Get-NetNat timed out. Check the Windows management service.");
        }
        return InterpretProbe(process.ExitCode, await errors);
    }

    internal static void CheckFixedAddress(LanPlan expected, LanPlan actual)
    {
        if (actual.Index != expected.Index || !actual.Address.Equals(expected.Address) ||
            actual.Prefix != expected.Prefix || actual.NeedsChange)
            throw new InvalidOperationException($"Windows did not keep {expected.Address}/{expected.Prefix}. Check the Ethernet adapter and DHCP settings.");
    }

    public async Task StartAsync(AdapterRow source, AdapterRow target)
    {
        if (Active) throw new InvalidOperationException("Static gateway is already running.");
        var (lanIndex, wanIndex, prefix) = ValidateAdapters(source, target);
        var gateway = IPAddress.Parse(target.IPv4);
        // The worker owns just this NAT. EOF also requests cleanup if the UI process exits.
        var script = $$"""
            $ErrorActionPreference = 'Stop'
            $ProgressPreference = 'SilentlyContinue'
            $WarningPreference = 'SilentlyContinue'
            $name = 'HotspotManager-{{Guid.NewGuid():N}}'
            $lan = {{lanIndex}}
            $wan = {{wanIndex}}
            $created = $false
            $restore = $false
            try {
                if (@(Get-NetNat).Count) { throw 'Windows already has a NAT. Resolve the existing WinNAT configuration first.' }
                $route = Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' |
                    Sort-Object { $_.RouteMetric + $_.InterfaceMetric } | Select-Object -First 1
                if ($route.InterfaceIndex -ne $wan) { throw 'Select the Windows default Internet adapter as the source.' }
                $egress = Find-NetRoute -RemoteIPAddress '1.1.1.1' | Select-Object -First 1
                if ($egress.InterfaceIndex -ne $wan) { throw 'Windows currently routes Internet traffic through another adapter.' }
                $nic = Get-NetIPInterface -InterfaceIndex $lan -AddressFamily IPv4 -PolicyStore ActiveStore
                $ip = Get-NetIPAddress -InterfaceIndex $lan -IPAddress '{{gateway}}' -AddressFamily IPv4
                if ($ip.PrefixOrigin -ne 'Manual' -or $ip.AddressState -ne 'Preferred') { throw 'Check the static Ethernet address and look for duplicate IPs.' }
                New-NetNat -Name $name -InternalIPInterfaceAddressPrefix '{{prefix}}' -Confirm:$false | Out-Null
                $created = $true
                if ($nic.Forwarding -ne 'Enabled') {
                    Set-NetIPInterface -InterfaceIndex $lan -AddressFamily IPv4 -Forwarding Enabled -PolicyStore ActiveStore
                    $restore = $true
                }
                [Console]::WriteLine('READY')
                $null = [Console]::ReadLine()
            } catch {
                [Console]::Error.WriteLine([string]$_.InvocationInfo.MyCommand.Name + ': ' + $_.Exception.Message)
            }
            do {
                try {
                    if ($created) {
                        if (Get-NetNat | Where-Object Name -eq $name) {
                            Remove-NetNat -Name $name -Confirm:$false
                        }
                        $created = $false
                    }
                    if ($restore) {
                        $original = Get-NetAdapter -IncludeHidden | Where-Object { [guid]$_.InterfaceGuid -eq [guid]'{{Guid.Parse(target.Id)}}' }
                        if ($original -and $original.ifIndex -eq $lan) {
                            Set-NetIPInterface -InterfaceIndex $lan -AddressFamily IPv4 -Forwarding Disabled -PolicyStore ActiveStore
                        }
                    }
                    break
                } catch {
                    [Console]::WriteLine('Cleanup failed: ' + $_.Exception.Message)
                }
            } while ($null -ne [Console]::ReadLine())
            """;
        var info = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments = "-NoLogo -NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
            CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        _worker = Process.Start(info) ?? throw new InvalidOperationException("Could not start Windows PowerShell.");
        _errors = _worker.StandardError.ReadToEndAsync();
        var status = await _worker.StandardOutput.ReadLineAsync();
        if (status != "READY")
        {
            if (status != null) throw new InvalidOperationException(status);
            var error = await _errors;
            Release();
            throw new InvalidOperationException("Windows could not start WinNAT. " + error.Trim());
        }
        Gateway = target.IPv4;
    }

    public async Task<string> StopAsync()
    {
        var worker = _worker ?? throw new InvalidOperationException("No static gateway session.");
        if (!worker.HasExited)
        {
            await worker.StandardInput.WriteLineAsync("STOP");
            await worker.StandardInput.FlushAsync();
        }
        var error = await worker.StandardOutput.ReadLineAsync();
        if (error != null) throw new InvalidOperationException(error);
        await worker.WaitForExitAsync();
        if (worker.ExitCode != 0)
        {
            var details = await _errors!;
            throw new InvalidOperationException("Windows PowerShell stopped unexpectedly. Verify the gateway in Get-NetNat. " + details);
        }
        Release();
        return "Static gateway stopped.";
    }

    private void Release()
    {
        _worker?.Dispose();
        _worker = null;
        Gateway = null;
    }
}
