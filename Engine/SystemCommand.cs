using System.Diagnostics;

namespace HotspotManager.Engine;

internal static class SystemCommand
{
    // Drain both pipes concurrently, with one deadline for exit and pipe completion.
    internal static async Task<string> ReadAsync(ProcessStartInfo start, TimeSpan timeout)
    {
        start.UseShellExecute = false;
        start.RedirectStandardOutput = start.RedirectStandardError = true;
        using var process = Process.Start(start) ?? throw new IOException("Could not start " + start.FileName);
        using var deadline = new CancellationTokenSource(timeout);
        var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
        var error = process.StandardError.ReadToEndAsync(deadline.Token);
        try
        {
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            await Task.WhenAll(output, error).WaitAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (Exception ex) { Trace.TraceWarning(ex.Message); }
            throw new TimeoutException(Path.GetFileName(start.FileName) + " timed out.");
        }
        if (process.ExitCode != 0)
        {
            var detail = (await error.ConfigureAwait(false)).Trim();
            if (detail.Length == 0) detail = (await output.ConfigureAwait(false)).Trim();
            throw new InvalidOperationException($"{Path.GetFileName(start.FileName)} ({process.ExitCode}): {detail}");
        }
        return await output.ConfigureAwait(false);
    }
}
