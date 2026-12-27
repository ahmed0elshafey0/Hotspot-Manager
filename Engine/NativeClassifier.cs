using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading.Channels;

namespace HotspotManager.Engine;

// The optional helper is isolated from capture. A crash, a stalled pipe or a
// full queue must never stall the meter, quota enforcement or routing.
internal sealed class NativeClassifier : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<(string Host, string Mac, IPAddress Client, IPAddress Server)> _queue =
        Channel.CreateBounded<(string, string, IPAddress, IPAddress)>(128);
    private volatile string _state = "starting";
    private long _checked, _matched;
    public string Status => $"nDPI {_state} · {Interlocked.Read(ref _checked)} names · {Interlocked.Read(ref _matched)} matches";
    internal NativeClassifier(Action<NativeClassifier, string, IPAddress, IPAddress> match, string? testDirectory = null)
    {
        _ = Task.Run(() => Run(match, _stop.Token, testDirectory));
    }

    public void Submit(string host, string mac, IPAddress client, IPAddress server)
    {
        if (host.Length <= 253 && Uri.CheckHostName(host) == UriHostNameType.Dns &&
            !host.Any(char.IsControl)) _queue.Writer.TryWrite((host, mac, client, server));
    }

    private async Task Run(Action<NativeClassifier, string, IPAddress, IPAddress> match, CancellationToken token, string? testDirectory)
    {
        var directory = testDirectory ?? Path.Combine(AppContext.BaseDirectory, "Classifier");
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(Path.Combine(directory, "Classifier.exe"))
            {
                WorkingDirectory = directory, CreateNoWindow = true, UseShellExecute = false,
                RedirectStandardInput = true, RedirectStandardOutput = true
            }
        };
        try
        {
            token.ThrowIfCancellationRequested();
            process.Start();
            async Task<string?> Read()
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(5000);
                return await process.StandardOutput.ReadLineAsync(timeout.Token);
            }
            if (await Read() != "ready") throw new InvalidDataException();
            _state = "ready";
            await foreach (var item in _queue.Reader.ReadAllAsync(token))
            {
                token.ThrowIfCancellationRequested();
                await process.StandardInput.WriteLineAsync(item.Host.AsMemory(), token);
                var response = await Read();
                if (response is not ("tiktok" or "other")) throw new InvalidDataException();
                Interlocked.Increment(ref _checked);
                if (response == "tiktok" && !token.IsCancellationRequested)
                {
                    Interlocked.Increment(ref _matched);
                    match(this, item.Mac, item.Client, item.Server);
                }
            }
        }
        catch (Exception) { _state = "unavailable · built-in rules only"; }
        finally
        {
            _queue.Writer.TryComplete();
            try { if (!process.HasExited) process.Kill(); } catch { }
        }
    }

    public void Dispose()
    {
        _queue.Writer.TryComplete();
        _stop.Cancel();
    }
}
