using System.IO;
using System.Security.Principal;

namespace HotspotManager.Services;

internal static class StartupTask
{
    private const string Name = "RoutePilot.Logon";

    internal sealed record Launch(string Program, string Arguments, int RunLevel);

    internal static Launch Resolve(string executable)
    {
        var exe = Path.GetFullPath(executable);
        var folder = Path.GetDirectoryName(exe)!;
        if (!File.Exists(exe) || !Path.GetExtension(exe).Equals(".exe",StringComparison.OrdinalIgnoreCase))
            throw new FileNotFoundException("RoutePilot executable not found.", exe);

        // Silent elevation is restricted to the protected installer location.
        // A portable copy can be replaced by the user, so it must go through UAC.
        var standard = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "RoutePilot", "HotspotManager.exe");
        if (string.Equals(exe, standard, StringComparison.OrdinalIgnoreCase) &&
            !File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint) &&
            !File.GetAttributes(exe).HasFlag(FileAttributes.ReparsePoint))
            return new(exe,"--logon",1);

        var shell = Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        if (!File.Exists(shell)) throw new FileNotFoundException("Windows PowerShell is unavailable.", shell);
        // Represent the path as data, including quotes, Unicode and scheduler substitutions.
        var pathBytes = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(exe));
        var path = $"([Text.Encoding]::Unicode.GetString([Convert]::FromBase64String('{pathBytes}')))";
        return new(shell, $"-NoProfile -NonInteractive -Command \"Start-Process -FilePath {path} -ArgumentList '--logon' -Verb RunAs\"", 0);
    }

    public static void Configure(bool enabled, string taskName = Name)
    {
        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        scheduler.Connect();
        dynamic root = scheduler.GetFolder("\\");
        if (!enabled)
        {
            try { root.DeleteTask(taskName, 0); }
            catch (Exception e) when ((uint)e.HResult == 0x80070002) { }
            return;
        }
        var launch = Resolve(Environment.ProcessPath ?? throw new InvalidOperationException("RoutePilot path unavailable."));
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User!.Value;
        dynamic task = scheduler.NewTask(0);
        task.Principal.UserId = sid;
        task.Principal.RunLevel = launch.RunLevel;
        task.Principal.LogonType = 3; // Interactive token only, no stored password.
        task.Settings.MultipleInstances = 2;
        task.Settings.ExecutionTimeLimit = "PT0S";
        task.Settings.StartWhenAvailable = true;
        if(launch.RunLevel==1)
        {
            // Only the installed task directly owns the process and sees its exit code.
            task.Settings.RestartInterval = "PT1M";
            task.Settings.RestartCount = 3;
        }
        task.Settings.DisallowStartIfOnBatteries = false;
        task.Settings.StopIfGoingOnBatteries = false;
        dynamic trigger = task.Triggers.Create(9);
        trigger.UserId = sid;
        trigger.Delay = "PT10S";
        dynamic action = task.Actions.Create(0);
        action.Path = launch.Program;
        action.WorkingDirectory = Path.GetDirectoryName(launch.Program);
        action.Arguments = launch.Arguments;
        root.RegisterTaskDefinition(taskName, task, 6, sid, null, 3);
    }
}
