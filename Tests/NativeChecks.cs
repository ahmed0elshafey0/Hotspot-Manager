using System.Net;
using System.Net.Quic;
using System.Net.Security;
using System.Net.Sockets;
using System.Buffers.Binary;
using HotspotManager.Engine;

internal static class NativeChecks
{
    public static async Task Run(string root)
    {
        var family = FamilyDomains.Load(root);
        if (family.Count < 100000 || !family.Matches("www.pornhub.com") || family.Matches("www.wikipedia.org"))
            throw new InvalidDataException("Packaged family list failed checks");
        Console.WriteLine($"Family list checks passed: {family.Count} domains");
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var udp = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var helper = new NativeClassifier((_, mac, _, _, profile, _, _) =>
            (mac == "quic" ? udp : done).TrySetResult(mac + "/" + profile), Path.Combine(root, "Classifier"));
        helper.Submit("example.org", "unrelated", IPAddress.Loopback, IPAddress.Parse("192.0.2.1"));
        helper.Submit("www.tiktok.com", "expected", IPAddress.Loopback, IPAddress.Parse("192.0.2.2"));
        if (await done.Task.WaitAsync(TimeSpan.FromSeconds(15)) != "expected/tiktok.com")
            throw new InvalidDataException("Wrong nDPI match");
        Console.WriteLine("Windows nDPI integration passed: " + helper.Status);

        // Generate a real client connection start entirely on loopback. No DNS
        // resolution, outside server or certificate validation override.
        // .NET 8 marks the loopback MsQuic client as preview. Keep the opt-in local to this test.
#pragma warning disable CA2252
        if (!OperatingSystem.IsWindows() || !QuicConnection.IsSupported)
        {
            Console.WriteLine("No MsQuic runtime for loopback test");
            return;
        }
        using var sink = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var connect = QuicConnection.ConnectAsync(new QuicClientConnectionOptions
        {
            RemoteEndPoint = sink.Client.LocalEndPoint!,
            DefaultCloseErrorCode = 0, DefaultStreamErrorCode = 0,
            ClientAuthenticationOptions = new SslClientAuthenticationOptions
            {
                TargetHost = "www.facebook.com",
                ApplicationProtocols = [new SslApplicationProtocol("h3")]
            }
        }, limit.Token).AsTask();
        var sample = (await sink.ReceiveAsync(limit.Token)).Buffer;
        limit.Cancel();
        try { await using var connection = await connect; }
        catch (OperationCanceledException) { }
        catch (QuicException) { }
#pragma warning restore CA2252
        byte[] packet = new byte[28 + sample.Length];
        packet[0] = 0x45;
        packet[8] = 64;
        packet[9] = 17;
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(2), (ushort)packet.Length);
        var client = IPAddress.Parse("192.168.1.161");
        client.GetAddressBytes().CopyTo(packet, 12);
        IPAddress.Parse("192.0.2.5").GetAddressBytes().CopyTo(packet, 16);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(20), 50300);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(22), 443);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(24), (ushort)(sample.Length + 8));
        sample.CopyTo(packet, 28);
        helper.ObserveUdp(packet, "quic", [client]);
        if (await udp.Task.WaitAsync(TimeSpan.FromSeconds(10)) != "quic/facebook.com")
            throw new InvalidDataException("Unexpected QUIC classification");
        Console.WriteLine("Loopback QUIC classification passed: " + helper.Status);
    }
}
