using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace HotspotManager.Engine;

// Optional DNS endpoint for approved clients. Never stop SharedAccess, steal
// an occupied socket, change DHCP, or listen on the Internet-facing adapter.
internal sealed class LocalDnsFilter : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private const int MaxRequests = 32;
    private readonly SemaphoreSlim _slots = new(MaxRequests);
    private Task _listeners = Task.CompletedTask;
    private readonly object _shutdown = new();
    private Task? _stopped;
    private readonly UdpClient _udp;
    private readonly TcpListener? _tcp;
    private readonly Func<IPAddress, bool> _allowed;
    private readonly IPEndPoint _upstream;
    internal static readonly IPEndPoint FamilyPrimary = new(IPAddress.Parse("1.1.1.3"), 53);
    private static readonly IPEndPoint FamilyBackup = new(IPAddress.Parse("1.0.0.3"), 53);
    private readonly IPEndPoint[] _familyResolvers;
    private sealed record Policy(string[] Rules, bool ReduceQuic, bool LimitEncrypted, bool Family);
    private volatile Policy _policy = new([], false, false, false);
    private static readonly string[] SecureDnsHosts = [
        "dns.google", "dns.google.com", "cloudflare-dns.com", "one.one.one.one", "dns.quad9.net",
        "dns.adguard-dns.com", "dns.nextdns.io", "doh.opendns.com", "doh.cleanbrowsing.org",
        "_dns.resolver.arpa"
    ];
    private long _hints, _encrypted;
    private long _denied, _allowedCount, _failed;
    public IPAddress Address { get; }
    internal int Port => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
    public IPAddress Upstream => _upstream.Address;
    public string Status => (_policy.Family ? "Adult site filtering via Cloudflare Families · " : "") + Counters;
    private string Counters => Interlocked.Read(ref _denied) + Interlocked.Read(ref _allowedCount) + Interlocked.Read(ref _hints) + Interlocked.Read(ref _encrypted) + Interlocked.Read(ref _failed) == 0
        ? $"Waiting for DNS queries · set client DNS to {Address}"
        : $"DNS {Address} · refused {Interlocked.Read(ref _denied)} · relayed {Interlocked.Read(ref _allowedCount)} · HTTPS hints suppressed {Interlocked.Read(ref _hints)} · secure DNS names denied {Interlocked.Read(ref _encrypted)} · errors {Interlocked.Read(ref _failed)}";
    public void SetRules(string[] rules, bool reduceQuic = false, bool limitEncrypted = false, bool family = false) =>
        _policy = new(rules, reduceQuic, limitEncrypted, family);

    internal LocalDnsFilter(IPAddress address, IPEndPoint upstream, Func<IPAddress, bool> allowed,
        string[] rules, int port = 53, bool reduceQuic = false, bool limitEncrypted = false,
        bool family = false, IPEndPoint[]? familyResolvers = null)
    {
        if (address.Equals(IPAddress.Any) || address.Equals(upstream.Address))
            throw new ArgumentException("DNS needs a separate upstream server.");
        _udp = new UdpClient(AddressFamily.InterNetwork);
        Address = address;
        _upstream = upstream;
        _allowed = allowed;
        _familyResolvers = familyResolvers ?? [FamilyPrimary, FamilyBackup];
        SetRules(rules, reduceQuic, limitEncrypted, family);
        try
        {
            _udp.ExclusiveAddressUse = true;
            _udp.Client.Bind(new IPEndPoint(address, port));
            _tcp = new TcpListener(address, Port);
            _tcp.ExclusiveAddressUse = true;
            _tcp.Start(16);
            _listeners = Task.WhenAll(ReceiveUdp(_stop.Token), ReceiveTcp(_stop.Token));
        }
        catch { Dispose(); throw; }
    }

    internal static string? Question(byte[] packet, bool response = false)
    {
        if (packet.Length < 17 || packet.Length > 4096 ||
            (packet[2] & 0xf8) != (response ? 128 : 0) || packet[4] != 0 || packet[5] != 1) return null;
        int pos = 12;
        var host = new StringBuilder();
        while (pos < packet.Length)
        {
            int size = packet[pos++];
            if (size == 0)
                return pos + 4 <= packet.Length && host.Length is > 0 and <= 253 &&
                    packet[pos+2] == 0 && packet[pos+3] == 1 ? host.ToString().ToLowerInvariant() : null;
            if (size > 63 || pos + size > packet.Length || pos + size > 266) return null;
            if (host.Length > 0) host.Append('.');
            for (int i = 0; i < size; i++)
            {
                char c = (char)packet[pos++];
                if (!char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_') return null;
                host.Append(c);
            }
        }
        return null;
    }

    internal Func<IPAddress,string,bool>? ClientDenied { get; set; }

    internal static bool Deny(string host, string[] rules) => rules.Any(r => NetworkPolicy.MatchesSite(r, host));

    internal static byte[] ErrorReply(byte[] query, int nameLength, byte code)
    {
        var reply = query[..(18 + nameLength)];
        reply[2] = (byte)(0x80 | (query[2] & 1));
        reply[3] = (byte)(0x80 | code);
        Array.Clear(reply, 6, 6);
        return reply;
    }

    internal event Action<IPAddress, string, string>? Refused;

    private async Task<byte[]?> Answer(byte[] query, bool stream, IPAddress clientIp, CancellationToken token)
    {
        var host = Question(query);
        if (host == null || query[6] != 0 || query[7] != 0 || query[8] != 0 || query[9] != 0) return null;
        var policy = _policy;
        if (policy.LimitEncrypted && SecureDnsHosts.Any(h => host == h || host.EndsWith("." + h, StringComparison.Ordinal)))
        {
            Interlocked.Increment(ref _encrypted);
            Refused?.Invoke(clientIp, host, "Secure DNS refusal");
            return ErrorReply(query, host.Length, 3);
        }
        bool familyMatch = policy.Family && FamilyDomains.Current.Matches(host);
        if (Deny(host, policy.Rules) || familyMatch || ClientDenied?.Invoke(clientIp,host) == true)
        {
            Interlocked.Increment(ref _denied);
            Refused?.Invoke(clientIp, host, familyMatch ? "Family DNS refusal" : "Local DNS refusal");
            return ErrorReply(query, host.Length, 3); // NXDOMAIN
        }
        // Remove HTTPS RR discovery for opt-in clients. This does not prevent
        // cached Alt-Svc, direct-IP access or QUIC with another resolver.
        if (policy.ReduceQuic && BinaryPrimitives.ReadUInt16BigEndian(query.AsSpan(14 + host.Length)) == 65)
        {
            Interlocked.Increment(ref _hints);
            return ErrorReply(query, host.Length, 0); // NODATA, leave A/AAAA usable
        }
        try
        {
            // Never retry a family request through the unfiltered source resolver.
            var reply = policy.Family
                ? await FamilyReply(query, host, stream, token)
                : await Forward(_upstream, query, host, stream, 3000, token);
            if (!policy.Family && _policy.Family) return ErrorReply(query, host.Length, 2);
            Interlocked.Increment(ref _allowedCount);
            return reply;
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            Interlocked.Increment(ref _failed);
            return ErrorReply(query, host.Length, 2); // SERVFAIL
        }
    }

    private async Task<byte[]> FamilyReply(byte[] query, string host, bool stream, CancellationToken token)
    {
        foreach (var resolver in _familyResolvers)
        {
            if (resolver.Address.Equals(Address)) continue;
            try
            {
                var reply = await Forward(resolver, query, host, stream, 1500, token);
                if ((reply[3] & 15) != 2) return reply;
            }
            catch (Exception ex) when (!token.IsCancellationRequested &&
                ex is IOException or SocketException or InvalidDataException or OperationCanceledException) { }
        }
        throw new IOException("Family DNS unavailable.");
    }

    private static async Task<byte[]> Forward(IPEndPoint resolver, byte[] query, string host, bool stream,
        int timeout, CancellationToken token)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
        wait.CancelAfter(timeout);
        byte[] reply;
        if (stream)
        {
            using var client = new TcpClient(resolver.AddressFamily);
            await client.ConnectAsync(resolver.Address, resolver.Port, wait.Token);
            var network = client.GetStream();
            await WriteMessage(network, query, wait.Token);
            reply = await ReadMessage(network, wait.Token);
        }
        else
        {
            using var socket = new UdpClient(resolver.AddressFamily);
            socket.Connect(resolver);
            await socket.SendAsync(query.AsMemory(), wait.Token);
            reply = (await socket.ReceiveAsync(wait.Token)).Buffer;
        }
        if (Question(reply, true) != host || reply[0] != query[0] || reply[1] != query[1] ||
            !reply.AsSpan(12, host.Length + 6).SequenceEqual(query.AsSpan(12, host.Length + 6)))
            throw new InvalidDataException();
        return reply;
    }

    private static async Task<byte[]> ReadMessage(NetworkStream network, CancellationToken token)
    {
        var header = new byte[2];
        await network.ReadExactlyAsync(header, token);
        int length = BinaryPrimitives.ReadUInt16BigEndian(header);
        if (length is < 17 or > 4096) throw new InvalidDataException();
        var message = new byte[length];
        await network.ReadExactlyAsync(message, token);
        return message;
    }

    private static async Task WriteMessage(NetworkStream network, byte[] message, CancellationToken token)
    {
        var header = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(header, checked((ushort)message.Length));
        await network.WriteAsync(header, token);
        await network.WriteAsync(message, token);
    }

    private async Task ReceiveUdp(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var request = await _udp.ReceiveAsync(token).ConfigureAwait(false);
                if (_allowed(request.RemoteEndPoint.Address) && _slots.Wait(0)) _ = HandleUdp(request, token);
            }
            catch when (token.IsCancellationRequested) { return; }
            catch { Interlocked.Increment(ref _failed); await Task.Delay(100); }
        }
    }

    private async Task HandleUdp(UdpReceiveResult request, CancellationToken token)
    {
        try
        {
            var reply = await Answer(request.Buffer, false, request.RemoteEndPoint.Address, token);
            if (reply != null) await _udp.SendAsync(reply.AsMemory(), request.RemoteEndPoint, token);
        }
        catch { Interlocked.Increment(ref _failed); }
        finally { _slots.Release(); }
    }

    private async Task ReceiveTcp(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var client = await _tcp!.AcceptTcpClientAsync(token).ConfigureAwait(false);
                try
                {
                    if (client.Client.RemoteEndPoint is IPEndPoint remote && _allowed(remote.Address) && _slots.Wait(0))
                        _ = HandleTcp(client, token);
                    else client.Dispose();
                }
                catch { client.Dispose(); throw; }
            }
            catch when (token.IsCancellationRequested) { return; }
            catch { Interlocked.Increment(ref _failed); await Task.Delay(100); }
        }
    }

    private async Task HandleTcp(TcpClient client, CancellationToken token)
    {
        try
        {
            using (client)
            using (var wait = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                wait.CancelAfter(5000);
                var network = client.GetStream();
                var reply = await Answer(await ReadMessage(network, wait.Token), true,
                    ((IPEndPoint)client.Client.RemoteEndPoint!).Address, wait.Token);
                if (reply != null) await WriteMessage(network, reply, wait.Token);
            }
        }
        catch { Interlocked.Increment(ref _failed); }
        finally { _slots.Release(); }
    }

    public void Dispose() => _ = StopAsync();

    internal Task StopAsync()
    {
        lock (_shutdown) return _stopped ??= StopCoreAsync();
    }

    private async Task StopCoreAsync()
    {
        var cancelled = _stop.CancelAsync();
        _udp.Dispose();
        _tcp?.Stop();

        try
        {
            await Task.WhenAll(cancelled, _listeners).ConfigureAwait(false);
        }
        finally
        {
            // Each handler keeps its slot through socket and token disposal.
            for (int i = 0; i < MaxRequests; i++) await _slots.WaitAsync().ConfigureAwait(false);
            _slots.Dispose();
            _stop.Dispose();
        }
    }
}
