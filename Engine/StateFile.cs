using System.Text.Json;

namespace HotspotManager.Engine;

// An unreadable file may be locked temporarily. Never replace it with empty defaults.
// For malformed JSON retain the exact original alongside any future replacement.
internal sealed class StateFile
{
    internal bool LoadFailed { get; private set; }
    private bool _readOnly;

    internal T Read<T>(string path, Action<T> validate) where T : class, new()
    {
        LoadFailed = _readOnly = false;
        try
        {
            var item = JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? throw new InvalidDataException();
            validate(item);
            return item;
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
        catch (Exception ex)
        {
            LoadFailed = _readOnly = true;
            System.Diagnostics.Trace.TraceError($"Reading {Path.GetFileName(path)}: {ex.Message}");
            if (ex is JsonException or InvalidDataException)
            {
                try
                {
                    File.Copy(path, path + "." + Guid.NewGuid().ToString("N") + ".invalid");
                    _readOnly = false;
                }
                catch (Exception copy) { System.Diagnostics.Trace.TraceError(copy.Message); }
            }
            return new();
        }
    }

    internal void RequireWritable()
    {
        if (_readOnly) throw new IOException("Original settings could not be read or backed up. Restart after restoring file access.");
    }
}
