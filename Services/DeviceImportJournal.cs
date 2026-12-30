using System.IO;
using Microsoft.Data.Sqlite;

namespace HotspotManager.Services;

// Only the single engine owner may use this journal. SQLite commits the receipt
// together with the device rows. Before that point the original files win.
public sealed partial class DatabaseService
{
    private static IEnumerable<string> PolicyFiles(bool profile)
    {
        yield return "quota-state.json";
        yield return "engine-traffic-state.json";
        yield return "engine-traffic-state.json.access.json";
        if (profile) yield return "engine-settings.json";
    }
    private string PolicyFolder => Path.GetDirectoryName(Path.GetFullPath(_dbPath))!;
    private string PendingImport => Path.Combine(PolicyFolder, "device-import.pending");

    internal string BeginDeviceImport(bool profile = false)
    {
        if (Directory.Exists(PendingImport)) throw new IOException("Resolve the interrupted import first.");
        var id = Guid.NewGuid().ToString("N");
        var staging = Path.Combine(PolicyFolder, "device-import." + id);
        Directory.CreateDirectory(staging);
        try
        {
            WriteDurable(Path.Combine(staging, "receipt"), System.Text.Encoding.ASCII.GetBytes(id));
            foreach (var name in PolicyFiles(profile))
            {
                byte[] bytes;
                try { bytes = File.ReadAllBytes(Path.Combine(PolicyFolder, name)); }
                catch (FileNotFoundException)
                {
                    WriteDurable(Path.Combine(staging, name + ".absent"), []);
                    continue;
                }
                WriteDurable(Path.Combine(staging, name), bytes);
            }
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT OR REPLACE INTO Settings(Key,Value) VALUES('LastDeviceImport',$pending)";
            command.Parameters.AddWithValue("$pending", (profile ? "profile:" : "pending:") + id);
            command.ExecuteNonQuery();
            Directory.Move(staging, PendingImport);
            return id;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }

    private static void WriteDurable(string path, byte[] bytes)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(true);
    }

    // Run once under the engine lease, before any new import. Never infer ownership
    // from a folder prefix alone, recurse into a junction, or touch a pending journal.
    internal void CleanupImportStaging()
    {
        if (!Directory.Exists(PolicyFolder)) return;
        try
        {
            var known=PolicyFiles(true).SelectMany(name=>new[]{name,name+".absent"}).Append("receipt")
                .ToHashSet(StringComparer.Ordinal);
            foreach (var dir in new DirectoryInfo(PolicyFolder).EnumerateDirectories("device-import.*"))
            {
                var index=dir.Name.StartsWith("device-import.done.",StringComparison.Ordinal) ?
                    "device-import.done.".Length : "device-import.".Length;
                var id=dir.Name[index..];
                if (!Guid.TryParseExact(id,"N",out _) || (dir.Attributes & FileAttributes.ReparsePoint)!=0) continue;
                try
                {
                    var entries=dir.EnumerateFileSystemInfos().Take(known.Count+1).ToArray();
                    if (entries.Length>known.Count || entries.Any(file=>!known.Contains(file.Name) ||
                        (file.Attributes & (FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)) continue;
                    if (entries.FirstOrDefault(f=>f.Name=="receipt") is not FileInfo receipt ||
                        receipt.Length!=32 || File.ReadAllText(receipt.FullName)!=id) continue;
                    foreach (var file in entries.Where(f=>f.Name!="receipt")) file.Delete();
                    receipt.Delete();
                    dir.Delete(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { System.Diagnostics.Trace.TraceWarning("Import staging cleanup deferred."); }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { System.Diagnostics.Trace.TraceWarning("Import staging folder unavailable."); }
    }

    internal void RecoverDeviceImport()
    {
        try { File.GetAttributes(PendingImport); }
        catch (FileNotFoundException) { return; }
        catch (DirectoryNotFoundException) { return; }
        var receipt = File.ReadAllText(Path.Combine(PendingImport, "receipt"));
        if (!Guid.TryParseExact(receipt, "N", out _) || !File.Exists(_dbPath))
            throw new InvalidDataException("Cannot verify the interrupted device import.");
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM Settings WHERE Key='LastDeviceImport'";
        var status = command.ExecuteScalar() as string;
        if (status != receipt)
        {
            var profile = status == "profile:" + receipt;
            if (!profile && status != "pending:" + receipt)
                throw new InvalidDataException("The pending device import does not match the database.");
            foreach (var name in PolicyFiles(profile))
            {
                var original = Path.Combine(PendingImport, name);
                var path = Path.Combine(PolicyFolder, name);
                if (File.Exists(original + ".absent"))
                {
                    File.Delete(path);
                    continue;
                }
                var bytes = File.ReadAllBytes(original);
                if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) continue;
                var temp = Path.Combine(PendingImport, Guid.NewGuid().ToString("N"));
                WriteDurable(temp, bytes);
                File.Move(temp, path, true);
            }
            // Mark a completed rollback so an old journal cannot later undo new choices.
            command.CommandText = "UPDATE Settings SET Value=$id WHERE Key='LastDeviceImport'";
            command.Parameters.AddWithValue("$id", receipt);
            command.ExecuteNonQuery();
        }
        // A second interruption during recovery must leave a complete journal.
        var retired = Path.Combine(PolicyFolder, "device-import.done." + receipt);
        Directory.Move(PendingImport, retired);
        try { Directory.Delete(retired, true); }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning(ex.Message); }
    }
}
