using System.Collections;
using System.Runtime.InteropServices;
using HotspotManager.Models;

namespace HotspotManager.Services;

/// <summary>
/// Controls Windows Internet Connection Sharing (ICS) through the supported
/// HNetCfg.HNetShare COM automation interface. The app never silently disables
/// an unrelated existing share: active sharing conflicts are reported instead.
/// </summary>
public sealed class InternetConnectionSharingService
{
    private const int SharingTypePublic = 0;
    private const int SharingTypePrivate = 1;

    public sealed record StartResult(bool WasAlreadyActive, string Message);

    private sealed record ConnectionInfo(
        object Connection,
        string Guid,
        string Name,
        string DeviceName,
        bool SharingEnabled,
        int? SharingType);

    // Explicit desktop repair only. Never force-stop dependents, modify the
    // service startup type, reset adapters, or replace an existing share.
    public static async Task RepairDhcpAsync()
    {
        var start = new System.Diagnostics.ProcessStartInfo
        {
            FileName = System.IO.Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-Command");
        start.ArgumentList.Add("""
            $ErrorActionPreference = 'Stop'
            $ics = New-Object -ComObject HNetCfg.HNetShare
            foreach ($connection in $ics.EnumEveryConnection) {
                if ($ics.INetSharingConfigurationForINetConnection($connection).SharingEnabled) {
                    throw 'Stop the active Windows ICS share before repairing DHCP.'
                }
            }
            $service = Get-Service -Name SharedAccess
            if ($service.Status -eq 'Running') {
                if ($service.DependentServices | Where-Object { $_.Status -ne 'Stopped' }) {
                    throw 'Another service depends on Windows sharing. Nothing was changed.'
                }
                Stop-Service -InputObject $service -ErrorAction Stop
                $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(15))
            }
            $service.Refresh()
            if ($service.Status -ne 'Stopped') { throw 'Windows sharing is busy. Retry shortly.' }
            $service.Start()
            $service.WaitForStatus('Running', [TimeSpan]::FromSeconds(15))
            """);
        using var process = System.Diagnostics.Process.Start(start)
            ?? throw new InvalidOperationException("Could not launch Windows PowerShell.");
        var errors = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new InvalidOperationException(errors.Trim());
    }

    public AdapterRow? ActiveWiredOutput(IEnumerable<AdapterRow> wired)
    {
        var type = Type.GetTypeFromProgID("HNetCfg.HNetShare");
        if (type == null) return null;
        var manager = Activator.CreateInstance(type)!;
        try
        {
            var connections = Enumerate(manager);
            return wired.FirstOrDefault(n => FindAdapter(connections, n) is
                { SharingEnabled: true, SharingType: SharingTypePrivate });
        }
        finally { Marshal.FinalReleaseComObject(manager); }
    }

    public string? GetSharingConflict(AdapterRow source, AdapterRow target)
    {
        ValidatePair(source, target);
        var type = Type.GetTypeFromProgID("HNetCfg.HNetShare")
            ?? throw new InvalidOperationException("Could not check Windows ICS.");
        var manager = Activator.CreateInstance(type)!;
        try
        {
            var active = Enumerate(manager).Where(c => c.SharingEnabled).ToList();
            if (active.Count == 0) return null;
            var names = string.Join(", ", active.Select(c =>
                $"{c.Name} ({(c.SharingType == SharingTypePublic ? "source" : "output")})"));
            if (active.Any(c => !MatchesRoute(c, source, target)))
                throw new InvalidOperationException($"Windows ICS is active on another route: {names}.\n\nOpen ncpa.cpl, open the shared source adapter's Properties > Sharing and turn off Internet Connection Sharing before retrying.");
            return names;
        }
        finally { Marshal.FinalReleaseComObject(manager); }
    }

    private static bool MatchesRoute(ConnectionInfo connection, AdapterRow source, AdapterRow target) =>
        (connection.SharingType == SharingTypePublic && NormalizeGuid(connection.Guid) == NormalizeGuid(source.Id)) ||
        (connection.SharingType == SharingTypePrivate && NormalizeGuid(connection.Guid) == NormalizeGuid(target.Id));

    public bool IsPairEnabled(AdapterRow source, AdapterRow target)
    {
        ValidatePair(source, target);
        var type = Type.GetTypeFromProgID("HNetCfg.HNetShare")
            ?? throw new InvalidOperationException("Could not check Windows ICS.");
        var manager = Activator.CreateInstance(type)!;
        try
        {
            var active = Enumerate(manager).Where(c => c.SharingEnabled).ToList();
            return active.Count == 2 && active.All(c => MatchesRoute(c, source, target)) &&
                active.Any(c => c.SharingType == SharingTypePublic) && active.Any(c => c.SharingType == SharingTypePrivate);
        }
        finally { Marshal.FinalReleaseComObject(manager); }
    }

    public StartResult Start(AdapterRow source, AdapterRow target, bool? expectedActive = null)
    {
        ValidatePair(source, target);
        var managerType = Type.GetTypeFromProgID("HNetCfg.HNetShare");
        if (managerType == null)
            throw new InvalidOperationException("Windows Internet Connection Sharing (HNetCfg.HNetShare) is unavailable on this system.");

        dynamic manager = Activator.CreateInstance(managerType)
            ?? throw new InvalidOperationException("Could not create the Windows ICS manager.");
        try
        {
            var connections = Enumerate((object)manager);
            var sourceInfo = FindAdapter(connections, source)
                ?? throw new InvalidOperationException($"Windows ICS could not match the source adapter '{source.Name}'. Refresh the adapter list and try again.");
            var targetInfo = FindAdapter(connections, target)
                ?? throw new InvalidOperationException($"Windows ICS could not match the target adapter '{target.Name}'. This adapter may not support ICS.");

            var active = connections.Where(c => c.SharingEnabled).ToList();
            var sourceIsPublic = sourceInfo.SharingEnabled && sourceInfo.SharingType == SharingTypePublic;
            var targetIsPrivate = targetInfo.SharingEnabled && targetInfo.SharingType == SharingTypePrivate;
            var onlyExpectedPair = active.All(c => SameConnection(c, sourceInfo) || SameConnection(c, targetInfo));

            var matching = active.Count == 2 && sourceIsPublic && targetIsPrivate && onlyExpectedPair;
            if (expectedActive.HasValue && expectedActive.Value != matching)
                throw new InvalidOperationException("Windows ICS changed during confirmation. Refresh and retry.");
            if (matching)
                return new StartResult(true, $"ICS is already active: {source.Name} → {target.Name}. Existing Windows sharing was left unchanged.");

            // EnableSharing(PUBLIC) automatically disables another public share on Windows.
            // Avoid unexpectedly disconnecting a different share (including Windows Hotspot).
            if (active.Count > 0)
            {
                var roles = string.Join(", ", active.Select(c => $"{c.Name} ({(c.SharingType == SharingTypePublic ? "Public/source" : c.SharingType == SharingTypePrivate ? "Private/target" : "Unknown role")})"));
                throw new InvalidOperationException(
                    "Windows already has Internet Connection Sharing enabled on another adapter or in a different role:\n" + roles +
                    "\n\nNothing was changed. Stop Windows Mobile Hotspot or disable the existing ICS share in Windows, then retry.");
            }

            bool sourceEnabledHere = false;
            try
            {
                dynamic sourceConfig = manager.INetSharingConfigurationForINetConnection(sourceInfo.Connection);
                dynamic targetConfig = manager.INetSharingConfigurationForINetConnection(targetInfo.Connection);
                sourceConfig.EnableSharing(SharingTypePublic);
                sourceEnabledHere = true;
                targetConfig.EnableSharing(SharingTypePrivate);
                return new StartResult(false, $"Ethernet sharing enabled: {source.Name} → {target.Name}. Windows ICS will manage the target adapter's private IPv4/DHCP configuration.");
            }
            catch
            {
                // Roll back only the source role created by this call if enabling the private side fails.
                if (sourceEnabledHere)
                {
                    try
                    {
                        dynamic rollbackConfig = manager.INetSharingConfigurationForINetConnection(sourceInfo.Connection);
                        if (Convert.ToBoolean(rollbackConfig.SharingEnabled)) rollbackConfig.DisableSharing();
                    }
                    catch { /* Preserve the original failure; status is rechecked by the caller. */ }
                }
                throw;
            }
        }
        catch (COMException ex)
        {
            throw new InvalidOperationException(
                $"Windows rejected the ICS operation (0x{ex.HResult:X8}). Confirm the source/target adapters are available, Windows Mobile Hotspot is stopped, and run RoutePilot as Administrator.\n\n{ex.Message}", ex);
        }
    }

    public string Stop(AdapterRow source, AdapterRow target)
    {
        ValidatePair(source, target);
        var managerType = Type.GetTypeFromProgID("HNetCfg.HNetShare");
        if (managerType == null)
            throw new InvalidOperationException("Windows Internet Connection Sharing (HNetCfg.HNetShare) is unavailable on this system.");

        dynamic manager = Activator.CreateInstance(managerType)
            ?? throw new InvalidOperationException("Could not create the Windows ICS manager.");
        try
        {
            var connections = Enumerate((object)manager);
            var sourceInfo = FindAdapter(connections, source)
                ?? throw new InvalidOperationException($"The source adapter '{source.Name}' was not found by Windows ICS.");
            var targetInfo = FindAdapter(connections, target)
                ?? throw new InvalidOperationException($"The target adapter '{target.Name}' was not found by Windows ICS.");
            var active = connections.Where(c => c.SharingEnabled).ToList();

            if (active.Any(c => !MatchesRoute(c, source, target)))
                throw new InvalidOperationException("Another unrelated ICS share is active. To avoid changing it, stop the sharing from Windows Settings and retry.");

            var changed = false;
            // Disable only the selected target/source interfaces, and only when they have sharing enabled.
            dynamic targetConfig = manager.INetSharingConfigurationForINetConnection(targetInfo.Connection);
            if (Convert.ToBoolean(targetConfig.SharingEnabled))
            {
                targetConfig.DisableSharing();
                changed = true;
            }
            dynamic sourceConfig = manager.INetSharingConfigurationForINetConnection(sourceInfo.Connection);
            if (Convert.ToBoolean(sourceConfig.SharingEnabled))
            {
                sourceConfig.DisableSharing();
                changed = true;
            }
            return changed
                ? $"ICS disabled for {source.Name} → {target.Name}. Windows may take a few seconds to release the target adapter's private IP settings."
                : "The selected adapter pair did not have an active ICS share.";
        }
        catch (COMException ex)
        {
            throw new InvalidOperationException($"Windows could not stop ICS (0x{ex.HResult:X8}).\n\n{ex.Message}", ex);
        }
    }

    public bool IsPairActive(AdapterRow source, AdapterRow target)
    {
        try
        {
            var managerType = Type.GetTypeFromProgID("HNetCfg.HNetShare");
            if (managerType == null) return false;
            dynamic manager = Activator.CreateInstance(managerType)!;
            var connections = Enumerate((object)manager);
            var sourceInfo = FindAdapter(connections, source);
            var targetInfo = FindAdapter(connections, target);
            return sourceInfo != null && sourceInfo.SharingEnabled && sourceInfo.SharingType == SharingTypePublic &&
                   targetInfo != null && targetInfo.SharingEnabled && targetInfo.SharingType == SharingTypePrivate;
        }
        catch { return false; }
    }

    private static List<ConnectionInfo> Enumerate(dynamic manager)
    {
        var result = new List<ConnectionInfo>();
        var collection = (IEnumerable)manager.EnumEveryConnection;
        foreach (var connection in collection)
        {
            if (connection == null) continue;
            try
            {
                dynamic props = manager.NetConnectionProps(connection);
                dynamic config = manager.INetSharingConfigurationForINetConnection(connection);
                var enabled = Convert.ToBoolean(config.SharingEnabled);
                int? role = enabled ? Convert.ToInt32(config.SharingConnectionType) : null;
                result.Add(new ConnectionInfo(
                    connection,
                    Convert.ToString(props.Guid) ?? string.Empty,
                    Convert.ToString(props.Name) ?? string.Empty,
                    Convert.ToString(props.DeviceName) ?? string.Empty,
                    enabled,
                    role));
            }
            catch
            {
                // Ignore adapters whose properties are not exposed by ICS; the requested pair
                // must still match a fully described connection, otherwise start safely fails.
            }
        }
        return result;
    }

    private static ConnectionInfo? FindAdapter(IEnumerable<ConnectionInfo> connections, AdapterRow adapter)
    {
        var targetGuid = NormalizeGuid(adapter.Id);
        // Never attach ICS to a replacement adapter by name. WFP and Npcap
        // protect the selected interface GUID only.
        return connections.FirstOrDefault(c => targetGuid.Length > 0 && NormalizeGuid(c.Guid) == targetGuid);
    }

    private static bool SameConnection(ConnectionInfo a, ConnectionInfo b) =>
        NormalizeGuid(a.Guid).Length > 0 && NormalizeGuid(a.Guid) == NormalizeGuid(b.Guid);

    private static string NormalizeGuid(string value) =>
        Guid.TryParse(value, out var id) ? id.ToString("D") : string.Empty;

    private static void ValidatePair(AdapterRow source, AdapterRow target)
    {
        if (source == null || target == null) throw new InvalidOperationException("Select both a source adapter and a target adapter.");
        if (SameAdapter(source, target)) throw new InvalidOperationException("Source and target cannot be the same adapter.");
        if (!Guid.TryParse(source.Id, out _) || !Guid.TryParse(target.Id, out _))
            throw new InvalidOperationException("Windows did not provide valid adapter IDs for the selected source and target.");
    }

    private static bool SameAdapter(AdapterRow a, AdapterRow b) =>
        a.Id.Equals(b.Id, StringComparison.OrdinalIgnoreCase) ||
        (NormalizeGuid(a.Id).Length > 0 && NormalizeGuid(a.Id) == NormalizeGuid(b.Id));
}
