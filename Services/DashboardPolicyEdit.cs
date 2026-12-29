using System.Security.Cryptography;
using System.Text.Json;
using HotspotManager.Engine;

namespace HotspotManager.Services;

internal sealed record DashboardPolicyEdit(string Revision, string Name, Guid? Id=null,
    double? Down=null, double? Up=null, string[]? Members=null, Guid? ProfileId=null,
    bool? Shared=null, decimal? AllowanceMb=null, int? RenewalDay=null, bool? CarryOver=null)
{
    // Usage changes with every sample. Only invalidate edits on configuration or cycle changes.
    internal static string Version(GroupPolicies p) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new { p.Profiles, groups=p.Groups.Select(g=>g with { Used=0 }) })));

    internal void Apply(GroupPolicies p, bool profile)
    {
        if (Revision!=Version(p)) throw new InvalidOperationException("Refresh group settings");
        var key=Id??Guid.NewGuid();
        if (profile)
        {
            if (Id.HasValue && !p.Profiles.Any(x=>x.Id==key)) throw new ArgumentException();
            p.SaveProfile(new(key,Name.Trim(),Down??throw new ArgumentException(),Up??throw new ArgumentException()));
            return;
        }
        if (Id.HasValue && !p.Groups.Any(x=>x.Id==key)) throw new ArgumentException();
        if (Members==null || Members.Any(string.IsNullOrWhiteSpace) || Shared==null ||
            AllowanceMb==null || AllowanceMb<0 || RenewalDay==null || CarryOver==null) throw new ArgumentException();
        p.SaveGroup(key,Name,Members,ProfileId,Shared.Value,checked((long)(AllowanceMb.Value*1048576m)),
            RenewalDay.Value,CarryOver.Value,DateTime.Today);
    }
}
