using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Channels;

namespace HotspotManager.Engine;

// Bounded local classifier. Only capture-side metadata and UDP connection starts
// are queued. Never wait for the helper on the meter thread.
internal sealed class NativeClassifier : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private readonly object _shutdown = new();
    private Task? _stopped;
    private sealed record Sample(string? Host, byte[]? Packet, string Mac, IPAddress Client, IPAddress Server, long Time);
    private readonly Channel<Sample> _queue = Channel.CreateBounded<Sample>(128);
    internal Func<string,bool>? ScopedHost { get; init; }
    internal Func<bool>? FamilyEnabled { get; init; }
    private volatile string _state = "starting";
    private long _checked, _matched, _udp, _skipped;
    public string Status => $"nDPI {_state} · TLS {Interlocked.Read(ref _checked)} · QUIC {Interlocked.Read(ref _udp)} · matches {Interlocked.Read(ref _matched)} · skipped {Interlocked.Read(ref _skipped)}";
    internal NativeClassifier(Action<NativeClassifier, string, IPAddress, IPAddress, string, string?, bool> match, string? testDirectory = null)
    {
        _worker = Task.Run(async () =>
        {
            try { await Run(match, _stop.Token, testDirectory).ConfigureAwait(false); }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
            catch (Exception ex) { _state = $"unavailable ({ex.GetType().Name}) · built-in rules active"; }
            finally
            {
                _queue.Writer.TryComplete();
                while (_queue.Reader.TryRead(out _)) { }
            }
        });
    }

    public void Submit(string host, string mac, IPAddress client, IPAddress server)
    {
        if (host.Length <= 253 && Uri.CheckHostName(host) == UriHostNameType.Dns &&
            host.All(c => char.IsAsciiLetterOrDigit(c) || c == '.' || c == '-'))
            Enqueue(new(host, null, mac, client, server, Environment.TickCount64));
    }

    private void Enqueue(Sample item)
    {
        if (!_queue.Writer.TryWrite(item)) Interlocked.Increment(ref _skipped);
    }

    // Only accept complete UDP datagrams with the QUIC v1/v2 Initial header,
    // without IP fragmentation, extension headers or application-stream packets.
    internal static int InitialLength(ReadOnlySpan<byte> ip)
    {
        if (ip.Length < 1228) return 0;
        bool v6 = ip[0] >> 4 == 6;
        int offset = v6 ? 40 : 20;
        if (v6 ? ip[6] != 17 : (ip[0] != 0x45 || ip[9] != 17 || (ip[6] & 63) != 0 || ip[7] != 0)) return 0;
        int length = v6 ? 40 + BinaryPrimitives.ReadUInt16BigEndian(ip[4..]) : BinaryPrimitives.ReadUInt16BigEndian(ip[2..]);
        if (length > ip.Length || length > 4096 || length < offset + 1208) return 0;
        var udp = ip[offset..length];
        if (BinaryPrimitives.ReadUInt16BigEndian(udp[2..]) != 443 ||
            BinaryPrimitives.ReadUInt16BigEndian(udp[4..]) != udp.Length) return 0;
        var version = BinaryPrimitives.ReadUInt32BigEndian(udp[9..]);
        return (version == 1 && (udp[8] & 240) == 192) ||
            (version == 0x6b3343cf && (udp[8] & 240) == 208) ? length : 0;
    }

    internal void ObserveUdp(ReadOnlySpan<byte> ip, string mac, IPAddress[] clients)
    {
        int size = InitialLength(ip);
        if (size == 0) return;
        int start = ip[0] == 0x45 ? 12 : 8, width = start == 12 ? 4 : 16;
        var client = new IPAddress(ip.Slice(start, width));
        if (!clients.Contains(client)) return;
        var server = new IPAddress(ip.Slice(start + width, width));
        if (!AppDnsTracker.PublicDestination(server)) return;
        var packet = ip[..size].ToArray();
        // Replace client addresses with documentation addresses in the private pipe.
        (width == 4 ? IPAddress.Parse("192.0.2.1") : IPAddress.Parse("2001:db8::1")).TryWriteBytes(packet.AsSpan(start), out _);
        Enqueue(new(null, packet, mac, client, server, Environment.TickCount64));
    }

    // Some Windows pipe operations cannot be interrupted by cancelling the await alone.
    // Bound the write and read together, and close the owned child on cancellation.
    internal static async Task<string> ExchangeAsync(Process child, string? input, CancellationToken token,
        int timeoutMs = 10000)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(timeoutMs);
        using var registration = timeout.Token.Register(static state =>
        {
            var process = (Process)state!;
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }, child);
        try
        {
            if (input!=null) await child.StandardInput.WriteLineAsync(input.AsMemory(), timeout.Token).ConfigureAwait(false);
            var line=await child.StandardOutput.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            timeout.Token.ThrowIfCancellationRequested();
            return line ?? throw new EndOfStreamException();
        }
        catch (Exception) when (timeout.IsCancellationRequested)
        {
            throw new OperationCanceledException(timeout.Token);
        }
    }

    // Process.Kill queues termination. Wait on the worker only, then close the
    // redirected streams we own. Never wait under a traffic monitor lock.
    internal static async Task CloseChildAsync(Process child)
    {
        try
        {
            if (!child.HasExited) child.Kill();
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await child.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
        catch (OperationCanceledException) { }
        finally
        {
            // Discard any buffered input instead of flushing to a stalled pipe.
            try { child.StandardInput.BaseStream.Dispose(); }
            catch (IOException) { }
            catch (InvalidOperationException) { }
            try { child.StandardOutput.Dispose(); }
            catch (IOException) { }
            catch (InvalidOperationException) { }
        }
    }

    private async Task Run(Action<NativeClassifier, string, IPAddress, IPAddress, string, string?, bool> match, CancellationToken token, string? testDirectory)
    {
        // Single-file builds may extract managed content into a temp directory.
        // Only use the installed sibling folder, never the working directory or PATH.
        var directory = testDirectory ?? Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, "Classifier");
        var exe = Path.Combine(directory, "Classifier.exe");
        for (int attempt = 0; attempt < 3 && !token.IsCancellationRequested; attempt++)
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo(exe)
                {
                    WorkingDirectory = directory, CreateNoWindow = true, UseShellExecute = false,
                    StandardInputEncoding = Encoding.ASCII, StandardOutputEncoding = Encoding.ASCII,
                    RedirectStandardInput = true, RedirectStandardOutput = true
                }
            };
            bool started = false;
            try
            {
                if (!File.Exists(exe)) throw new FileNotFoundException("Classifier.exe missing");
                started = process.Start();
                if (await ExchangeAsync(process,null,token) != "ready") throw new InvalidDataException();
                _state = "ready";
                await foreach (var item in _queue.Reader.ReadAllAsync(token))
                {
                    token.ThrowIfCancellationRequested();
                    if (Environment.TickCount64 - item.Time > 5000) { Interlocked.Increment(ref _skipped); continue; }
                    string input = item.Host ?? "@" + Convert.ToHexString(item.Packet!);
                    var response = await ExchangeAsync(process,input,token);
                    if (item.Host == null) Interlocked.Increment(ref _udp);
                    else Interlocked.Increment(ref _checked);
                    string? host = item.Host;
                    int split = response.IndexOf(':');
                    if (item.Host == null && split > 0)
                    {
                        host = response[(split + 1)..];
                        if (host.Length > 253 || Uri.CheckHostName(host) != UriHostNameType.Dns) host = null;
                        response = response[..split];
                    }
                    if (response == "other")
                    {
                        if (host == null || item.Host != null) continue;
                        if (FamilyEnabled?.Invoke() == true && FamilyDomains.Current.Matches(host)) response = FamilyDomains.Profile;
                        else if (ScopedHost?.Invoke(host) != true) continue;
                    }
                    else if (response is not ("tiktok.com" or "instagram.com" or "facebook.com" or "linkedin.com"))
                        throw new InvalidDataException();
                    if (!token.IsCancellationRequested)
                    {
                        Interlocked.Increment(ref _matched);
                        match(this, item.Mac, item.Client, item.Server, response, host, item.Host == null);
                    }
                }
                return;
            }
            catch (Exception) when (token.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                string reason = ex is FileNotFoundException ? "missing Classifier.exe" :
                    ex is OperationCanceledException ? "timeout" :
                    started && process.HasExited ? $"exit 0x{process.ExitCode:X8}" : $"{ex.GetType().Name} 0x{ex.HResult:X8}";
                _state = $"unavailable ({reason}) · built-in rules active";
            }
            finally
            {
                if (started) await CloseChildAsync(process).ConfigureAwait(false);
            }
            if (attempt < 2) await Task.Delay(TimeSpan.FromSeconds(3), token);
        }
        _queue.Writer.TryComplete();
    }

    internal static async Task<bool> SelfTest()
    {
        var first = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var helper = new NativeClassifier((_, _, _, _, profile, _, _) => first.TrySetResult(profile));
        helper.Submit("example.org", "", IPAddress.Loopback, IPAddress.Parse("192.0.2.2"));
        helper.Submit("www.tiktok.com", "", IPAddress.Loopback, IPAddress.Parse("192.0.2.2"));
        try { return await first.Task.WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false) == "tiktok.com"; }
        catch (TimeoutException) { return false; }
        finally { await helper.StopAsync().ConfigureAwait(false); }
    }

    internal Task StopAsync()
    {
        lock (_shutdown) return _stopped ??= DrainAsync();
    }

    private async Task DrainAsync()
    {
        _queue.Writer.TryComplete();
        try
        {
            await _stop.CancelAsync().ConfigureAwait(false);
            await _worker.ConfigureAwait(false);
        }
        finally { _stop.Dispose(); }
    }

    public void Dispose() => _ = StopAsync();
}
