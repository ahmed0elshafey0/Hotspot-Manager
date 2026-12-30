using System.Security.Cryptography;
using System.Text.Json;
using HotspotManager.Engine;

namespace HotspotManager.Services;

internal sealed record DashboardPolicyEdit(string Revision, string Name, Guid? Id=null,
    double? Down=null, double? Up=null, string[]? Members=null, Guid? ProfileId=null,
    bool? Shared=null, decimal? AllowanceMb=null, int? RenewalDay=null, bool? CarryOver=null,
    bool? ShareSpeed=null,double? AfterDown=null,double? AfterUp=null, decimal? ExtraMb=null)
{
    // Usage changes with every sample. Only invalidate edits on configuration or cycle changes.
    internal static string Version(GroupPolicies p) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new { p.Profiles, groups=p.Groups.Select(g=>g with { Used=0, Contributions=null }) })));

    internal void Manage(GroupPolicies p, string action)
    {
        // Recheck on the settled draft. Collecting pending bytes can renew a cycle.
        if (Revision!=Version(p)) throw new DashboardConflictException();
        var id = Id ?? throw new ArgumentException();
        switch (action)
        {
            case "deleteProfile": p.DeleteUnusedProfile(id); break;
            case "deleteGroup": p.DeleteGroup(id); break;
            case "resetGroup": p.ResetGroup(id); break;
            default: throw new ArgumentException();
        }
    }

    internal void Apply(GroupPolicies p, bool profile)
    {
        if (Revision!=Version(p)) throw new DashboardConflictException();
        var key=Id??Guid.NewGuid();
        if (profile)
        {
            if (Id.HasValue && !p.Profiles.Any(x=>x.Id==key)) throw new ArgumentException();
            p.SaveProfile(new(key,Name.Trim(),Down??throw new ArgumentException(),Up??throw new ArgumentException()));
            return;
        }
        if (Id.HasValue && !p.Groups.Any(x=>x.Id==key)) throw new ArgumentException();
        if (Members==null || Members.Any(string.IsNullOrWhiteSpace) || Shared==null ||
            ExtraMb < 0 || ExtraMb > long.MaxValue / 1048576m || AllowanceMb==null || AllowanceMb<0 || RenewalDay==null || CarryOver==null) throw new ArgumentException();
        var old=p.Groups.Find(g=>g.Id==key);
        p.SaveGroup(key,Name,Members,ProfileId,Shared.Value,checked((long)(AllowanceMb.Value*1048576m)),
            RenewalDay.Value,CarryOver.Value,DateTime.Today,ShareSpeed??old?.ShareSpeed??false,
            AfterDown??old?.AfterDown??1,AfterUp??old?.AfterUp??0.5);
        if (Shared.Value && ExtraMb is decimal extra)
        {
            int index = p.Groups.FindIndex(g => g.Id == key);
            p.Groups[index] = p.Groups[index] with { Extra = checked((long)(extra * 1048576m)) };
        }
    }
}
