using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HotspotManager.Services;

// One owner per Windows desktop session. Only the owner can create application state.
// The named pipe accepts a single activation request from the same Windows user.
internal sealed class SingleInstanceCoordinator : IDisposable
{
    internal const string ApplicationKey = "HotspotManager.8D0B7AA0";
    private const byte ActivateRequest = 1;
    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _stop = new();
    private Task? _listener;
    private bool _ownsMutex;
    private bool _disposed;

    internal SingleInstanceCoordinator(string key)
    {
        _mutex = new Mutex(false, @"Local\" + key + ".Instance");
        using var current = Process.GetCurrentProcess();
        _pipeName = key + ".Activate." + current.SessionId;
    }

    // Call on the startup thread, which also releases the mutex at application exit.
    internal bool TryAcquire()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_ownsMutex) return true;
        try { _ownsMutex = _mutex.WaitOne(0); }
        catch (AbandonedMutexException) { _ownsMutex = true; }
        return _ownsMutex;
    }

    internal void StartListening(Action activate)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_ownsMutex || _listener != null) throw new InvalidOperationException("Activation listener requires the instance lock.");
        _listener = ListenAsync(activate, _stop.Token);
        // Surface an initial pipe creation error during startup.
        if (_listener.IsFaulted) _listener.GetAwaiter().GetResult();
    }

    internal bool RequestActivation()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_ownsMutex) throw new InvalidOperationException("The owner already has the instance lock.");
        return RequestActivationAsync().GetAwaiter().GetResult();
    }

    private async Task<bool> RequestActivationAsync()
    {
        using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await client.ConnectAsync(timeout.Token).ConfigureAwait(false);
            // A shortcut launch may have permission to transfer foreground activation to the owner.
            if (GetNamedPipeServerProcessId(client.SafePipeHandle, out var pid))
                _ = AllowSetForegroundWindow(pid);
            await client.WriteAsync(new byte[] { ActivateRequest }, timeout.Token).ConfigureAwait(false);
            var ack = new byte[1];
            return await client.ReadAsync(ack, timeout.Token).ConfigureAwait(false) == 1 && ack[0] == ActivateRequest;
        }
        catch (IOException) { return false; }
        catch (OperationCanceledException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private async Task ListenAsync(Action activate, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            using var server = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await server.WaitForConnectionAsync(stop).ConfigureAwait(false);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(2));
                var request = new byte[1];
                if (await server.ReadAsync(request, timeout.Token).ConfigureAwait(false) != 1 ||
                    request[0] != ActivateRequest || stop.IsCancellationRequested) continue;
                activate();
                await server.WriteAsync(new byte[] { ActivateRequest }, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (OperationCanceledException) { /* Ignore silent clients and accept the next launch. */ }
            catch (IOException) { /* A disconnected client does not stop the listener. */ }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stop.Cancel();
        try { _listener?.GetAwaiter().GetResult(); }
        catch (Exception ex) { Trace.TraceWarning("Activation listener stopped: " + ex.Message); }
        finally
        {
            _stop.Dispose();
            if (_ownsMutex) _mutex.ReleaseMutex();
            _mutex.Dispose();
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
