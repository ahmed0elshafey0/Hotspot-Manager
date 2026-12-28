using System.IO;
using System.Security.Principal;

namespace HotspotManager.Services;

internal static class StartupTask
{
    private const string Name = "RoutePilot.Logon";

    public static void Configure(bool enabled)
    {
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "RoutePilot", "HotspotManager.exe");
        if (enabled && !string.Equals(Environment.ProcessPath, exe, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(UiLanguage.Current["RequireInstalled"]);
        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        scheduler.Connect();
        dynamic root = scheduler.GetFolder("\\");
        if (!enabled)
        {
            try { root.DeleteTask(Name, 0); }
            catch (System.Runtime.InteropServices.COMException e) when ((uint)e.HResult == 0x80070002) { }
            return;
        }
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User!.Value;
        dynamic task = scheduler.NewTask(0);
        task.Principal.UserId = sid;
        task.Principal.RunLevel = 1;
        task.Principal.LogonType = 3; // Interactive token only, no stored password.
        task.Settings.MultipleInstances = 2;
        task.Settings.ExecutionTimeLimit = "PT0S";
        task.Settings.DisallowStartIfOnBatteries = false;
        task.Settings.StopIfGoingOnBatteries = false;
        dynamic trigger = task.Triggers.Create(9);
        trigger.UserId = sid;
        trigger.Delay = "PT10S";
        dynamic action = task.Actions.Create(0);
        action.Path = exe;
        action.WorkingDirectory = Path.GetDirectoryName(exe);
        action.Arguments = "--logon";
        root.RegisterTaskDefinition(Name, task, 6, sid, null, 3);
    }
}
