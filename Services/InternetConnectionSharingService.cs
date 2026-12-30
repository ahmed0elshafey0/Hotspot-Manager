using System.Collections;
using System.Net.NetworkInformation;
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
    private const int SubscribersFailed = unchecked((int)0x80040201);
    private const int SharingTypePublic = 0;
    private const int SharingTypePrivate = 1;

    public sealed record StartResult(bool WasAlreadyActive, string Message);

    internal sealed record ConnectionInfo(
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
        await HotspotManager.Engine.SystemCommand.ReadAsync(start, TimeSpan.FromSeconds(45));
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

    // A configured ICS pair can survive a cable disconnect. Check the live links
    // only for status display. A disconnected pair still needs normal cleanup.
    internal static bool LinksUp(AdapterRow source, AdapterRow target, IEnumerable<string> upIds)
    {
        var ids = upIds.Select(NormalizeGuid).Where(id => id.Length != 0).ToHashSet();
        return !SameAdapter(source, target) && ids.Contains(NormalizeGuid(source.Id)) &&
            ids.Contains(NormalizeGuid(target.Id));
    }

    internal bool IsPairOnline(AdapterRow source, AdapterRow target) =>
        LinksUp(source, target, NetworkInterface.GetAllNetworkInterfaces()
            .Where(nic => nic.OperationalStatus == OperationalStatus.Up).Select(nic => nic.Id)) &&
        IsPairEnabled(source, target);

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

    [Flags]
    internal enum Roles { None = 0, Source = 1, Target = 2, Pair = Source | Target }

    // Only a role on the exact selected interface can be reused. Enabling a
    // public role in Windows can implicitly remove an unrelated public share.
    internal static Roles Classify(AdapterRow source, AdapterRow target, IEnumerable<ConnectionInfo> connections)
    {
        ValidatePair(source, target);
        var roles = Roles.None;
        int sources = 0, targets = 0;
        foreach (var connection in connections)
        {
            var id = NormalizeGuid(connection.Guid);
            if (id == NormalizeGuid(source.Id)) sources++;
            if (id == NormalizeGuid(target.Id)) targets++;
            if (!connection.SharingEnabled) continue;
            if (!MatchesRoute(connection, source, target))
                throw new InvalidOperationException($"Windows ICS is active on another adapter or in a different role ({connection.Name}). Check Windows sharing before retrying.");
            roles |= connection.SharingType == SharingTypePublic ? Roles.Source : Roles.Target;
        }
        if (sources != 1 || targets != 1)
            throw new InvalidOperationException($"Windows ICS could not uniquely identify '{source.Name}' and '{target.Name}'. Refresh the adapter list and retry.");
        return roles;
    }

    internal Roles InspectPair(AdapterRow source, AdapterRow target) => AccessPair(source, target);

    private static Roles AccessPair(AdapterRow source, AdapterRow target,
        Roles? expected = null, Roles role = Roles.None, bool enable = true)
    {
        var type = Type.GetTypeFromProgID("HNetCfg.HNetShare")
            ?? throw new InvalidOperationException("Windows Internet Connection Sharing is unavailable.");
        var manager = Activator.CreateInstance(type)
            ?? throw new InvalidOperationException("Could not create the Windows ICS manager.");
        bool writing = false;
        try
        {
            var connections = Enumerate(manager);
            var current = Classify(source, target, connections);
            if (expected == null) return current;
            // Re-read immediately before each write, including rollback.
            if (current != expected || role is not (Roles.Source or Roles.Target) || current.HasFlag(role) == enable)
                throw new InvalidOperationException("Windows ICS changed during startup. Refresh and retry.");
            var adapter = role == Roles.Source ? source : target;
            var info = FindAdapter(connections, adapter)!;
            dynamic config = ((dynamic)manager).INetSharingConfigurationForINetConnection(info.Connection);
            writing = true;
            if (enable) config.EnableSharing(role == Roles.Source ? SharingTypePublic : SharingTypePrivate);
            else config.DisableSharing();
            return current;
        }
        catch (COMException ex) when (!writing || ex.HResult != SubscribersFailed)
        {
            string operation = writing ? $"{(enable ? "enable" : "disable")} {role}" : "read adapters";
            throw new InvalidOperationException($"Windows ICS could not {operation} for {source.Name} → {target.Name} (0x{ex.HResult:X8}).\n\n{ex.Message}", ex);
        }
        finally { Marshal.FinalReleaseComObject(manager); }
    }

    internal async Task<StartResult> StartAsync(AdapterRow source, AdapterRow target, Roles expected)
    {
        await EnsurePairAsync(expected, () => InspectPair(source, target),
            (before, role, enable) => AccessPair(source, target, before, role, enable), Task.Delay);
        return expected == Roles.Pair
            ? new(true, $"ICS is already active: {source.Name} → {target.Name}. Existing Windows sharing was left unchanged.")
            : new(false, $"Ethernet sharing enabled: {source.Name} → {target.Name}.");
    }

    internal sealed class NotificationFailure(Roles role, Exception cause)
        : InvalidOperationException($"Windows did not confirm the ICS {role.ToString().ToLowerInvariant()} (0x80040201). Check the SharedAccess service and Mobile Hotspot.", cause) { }

    internal static async Task EnsurePairAsync(Roles expected, Func<Roles> read,
        Action<Roles, Roles, bool> change, Func<int, Task> delay)
    {
        var current = read();
        if (current != expected)
            throw new InvalidOperationException("Windows ICS changed during confirmation. Refresh and retry.");

        var added = Roles.None;
        try
        {
            foreach (var role in new[] { Roles.Source, Roles.Target })
            {
                if (current.HasFlag(role)) continue;
                var before = current;
                var required = before | role;
                for (int pass = 0; ; pass++)
                {
                    COMException? notification = null;
                    try
                    {
                        change(before, role, true);
                        added |= role;
                    }
                    catch (COMException ex) when (ex.HResult == SubscribersFailed)
                    {
                        // EnableSharing can commit before COM delivers its event.
                        // Attribute this role to our request only if it actually appears.
                        notification = ex;
                    }
                    bool unchanged = true;
                    for (int poll = 0; poll <= 16; poll++)
                    {
                        if (poll > 0) await delay(250);
                        current = read();
                        unchanged &= current == before;
                        if (current.HasFlag(role)) added |= role;
                        if (current.HasFlag(required)) break;
                    }
                    if (current.HasFlag(required)) break;
                    if (notification == null)
                        throw new InvalidOperationException("Windows did not confirm the selected ICS adapters. Refresh and retry.");
                    // Never repeat a write after a changed or ambiguous snapshot.
                    if (!unchanged)
                        throw new InvalidOperationException("Windows ICS changed during activation (0x80040201). Refresh and retry.", notification);
                    if (pass > 0) throw new NotificationFailure(role, notification);
                }
            }
        }
        catch
        {
            foreach (var role in new[] { Roles.Target, Roles.Source })
            {
                if (!added.HasFlag(role)) continue;
                try
                {
                    current = read();
                    if (current.HasFlag(role) && (current & ~(expected | added)) == Roles.None)
                        await RemoveRoleAsync(current, role, read, change, delay);
                }
                catch { break; } // Preserve the original error and leave unverified adapters alone.
            }
            throw;
        }
    }

    private static async Task<Roles> RemoveRoleAsync(Roles before, Roles role, Func<Roles> read,
        Action<Roles, Roles, bool> change, Func<int, Task> delay)
    {
        COMException? notification = null;
        try { change(before, role, false); }
        catch (COMException ex) when (ex.HResult == SubscribersFailed) { notification = ex; }
        for (int poll = 0; poll <= 16; poll++)
        {
            if (poll > 0) await delay(250);
            var current = read();
            if ((current & ~before) != Roles.None)
                throw new InvalidOperationException("ICS changed while disabling sharing. Check Windows sharing.");
            if (!current.HasFlag(role)) return current;
        }
        throw new InvalidOperationException($"Windows did not disable the ICS {role}." +
            (notification == null ? "" : " (0x80040201)"), notification);
    }

    // Only the interactive desktop may request a service restart, after explicit consent.
    // Recheck the same GUIDs before removing a leftover role and again before and after repair.
    internal Task RepairConfirmedAsync(AdapterRow source, AdapterRow target, Roles expected, Func<bool> canRepair) =>
        PrepareRepairAsync(expected, () => InspectPair(source, target),
            (before, role, enable) => AccessPair(source, target, before, role, enable),
            canRepair, RepairDhcpAsync, Task.Delay);

    internal static async Task PrepareRepairAsync(Roles expected, Func<Roles> read,
        Action<Roles, Roles, bool> change, Func<bool> canRepair, Func<Task> repair, Func<int, Task> delay)
    {
        void Verify(Roles allowed)
        {
            if (!canRepair() || read() != allowed)
                throw new InvalidOperationException("The selected adapters or Windows sharing changed. Repair cancelled.");
        }
        if (expected is not (Roles.None or Roles.Source or Roles.Target))
            throw new InvalidOperationException("An active ICS pair cannot be repaired during startup.");
        Verify(expected);
        if (expected != Roles.None)
            await RemoveRoleAsync(expected, expected, read, change, delay);
        Verify(Roles.None);
        await repair();
        Verify(Roles.None);
    }

    public string Stop(AdapterRow source, AdapterRow target)
    {
        Roles Read() => InspectPair(source, target);
        void Change(Roles before, Roles role, bool enable) => AccessPair(source, target, before, role, enable);
        // Called on the dedicated shutdown STA. Keep COM on this same thread throughout.
        static Task Pause(int ms) { System.Threading.Thread.Sleep(ms); return Task.CompletedTask; }
        var current = Read();
        if (current == Roles.None) return "The selected adapter pair did not have an active ICS share.";
        foreach (var role in new[] { Roles.Target, Roles.Source })
            if (current.HasFlag(role))
                current = RemoveRoleAsync(current, role, Read, Change, Pause).GetAwaiter().GetResult();
        return $"ICS disabled for {source.Name} → {target.Name}. Windows may take a few seconds to release the target adapter's private IP settings.";
    }

    private static List<ConnectionInfo> Enumerate(dynamic manager)
    {
        var result = new List<ConnectionInfo>();
        var collection = (IEnumerable)manager.EnumEveryConnection;
        foreach (var connection in collection)
        {
            if (connection == null) continue;
            bool enabled = false;
            try
            {
                dynamic config = manager.INetSharingConfigurationForINetConnection(connection);
                enabled = Convert.ToBoolean(config.SharingEnabled);
                dynamic props = manager.NetConnectionProps(connection);
                object? rawRole = enabled ? config.SharingConnectionType : null;
                int? role = rawRole == null ? null : Convert.ToInt32(rawRole);
                result.Add(new ConnectionInfo(
                    connection,
                    Convert.ToString(props.Guid) ?? string.Empty,
                    Convert.ToString(props.Name) ?? string.Empty,
                    Convert.ToString(props.DeviceName) ?? string.Empty,
                    enabled,
                    role));
            }
            catch (Exception ex) when (!enabled && ex.HResult != SubscribersFailed)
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
