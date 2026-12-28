namespace HotspotManager.Services;

internal static class DashboardFirewall
{
    private const string Name = "RoutePilot LAN dashboard (managed)";
    private static dynamic Create(string id) => Activator.CreateInstance(Type.GetTypeFromProgID(id, true)!)!;

    internal static void Remove()
    {
        dynamic policy = Create("HNetCfg.FwPolicy2");
        policy.Rules.Remove(Name);
    }

    internal static void Allow(LanDashboard dashboard)
    {
        dynamic rule = Create("HNetCfg.FWRule");
        rule.Name = Name;
        rule.ApplicationName = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot determine the RoutePilot executable.");
        rule.Direction = 1; // inbound
        rule.Protocol = 6; // TCP
        rule.LocalPorts = dashboard.Url.Port.ToString();
        rule.LocalAddresses = dashboard.Url.Host;
        rule.RemoteAddresses = dashboard.Subnet.ToString();
        rule.Profiles = 7; // also covers trusted Ethernet classified as Public by Windows
        rule.Action = 1;
        rule.Enabled = true;
        dynamic policy = Create("HNetCfg.FwPolicy2");
        policy.Rules.Remove(Name);
        policy.Rules.Add(rule);
    }
}
