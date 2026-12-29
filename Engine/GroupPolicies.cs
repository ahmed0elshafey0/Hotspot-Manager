namespace HotspotManager.Engine;

// Persist group usage separately from device totals. Moving a member changes only
// future charges. All mutation is serialized by the host's policy dispatcher.
public sealed record BandwidthProfile(Guid Id, string Name, double Down, double Up);
public sealed record DeviceGroup(Guid Id, string Name, string[] Members, Guid? ProfileId,
    bool Shared, long Allowance, int RenewalDay, long Used = 0, DateTime Cycle = default,
    long Extra = 0, bool CarryOver = false, long Carried = 0)
{
    public long AvailableBytes => Add(Add(Allowance, Extra), Carried);
    public bool Spent => Shared && Used >= AvailableBytes;
    private static long Add(long a,long b) => Math.Min(long.MaxValue - b, a) + b;

    internal DateTime CycleStart(DateTime now)
    {
        static DateTime At(DateTime month,int day) =>
            new(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year,month.Month)));
        var start = At(now,RenewalDay);
        return now.Date >= start ? start : At(start.AddMonths(-1),RenewalDay);
    }
    public DateTime Renewal(DateTime now)
    {
        var month = CycleStart(now).AddMonths(1);
        return new DateTime(month.Year,month.Month,Math.Min(RenewalDay,DateTime.DaysInMonth(month.Year,month.Month)));
    }

    internal DeviceGroup Charge(DateTime now,long bytes)
    {
        var start = CycleStart(now);
        var current = this;
        if (Cycle == default) current = this with { Cycle = start };
        else if (start > Cycle)
        {
            var consecutive = (start.Year-Cycle.Year)*12 + start.Month-Cycle.Month == 1;
            // Only unused base allowance rolls over, never a temporary top-up or prior carry.
            var carry = Shared && CarryOver && consecutive ? Math.Max(0,Allowance-Used) : 0;
            current = this with { Used = 0, Extra = 0, Carried = carry, Cycle = start };
        }
        return bytes <= 0 ? current : current with { Used = Add(current.Used,bytes) };
    }
}

internal readonly record struct EffectiveAccess(bool Allowed, double Down, double Up, string Reason);

public sealed class GroupPolicies
{
    public List<DeviceGroup> Groups { get; set; } = [];
    public List<BandwidthProfile> Profiles { get; set; } = [];

    public DeviceGroup? For(string mac) => Groups.Find(g => g.Members.Contains(mac,StringComparer.OrdinalIgnoreCase));

    public void SaveProfile(BandwidthProfile profile)
    {
        if (profile.Id == Guid.Empty || string.IsNullOrWhiteSpace(profile.Name) || profile.Name.Length > 60 ||
            profile.Name.Any(char.IsControl) || Profiles.Any(p=>p.Id!=profile.Id && p.Name.Equals(profile.Name,StringComparison.OrdinalIgnoreCase)) ||
            !ValidRate(profile.Down) || !ValidRate(profile.Up)) throw new ArgumentException("Invalid or duplicate profile.");
        int i = Profiles.FindIndex(p=>p.Id==profile.Id);
        if (i < 0) Profiles.Add(profile); else Profiles[i]=profile;
        static bool ValidRate(double value) => value==0 || value is >=0.01 and <=10000;
    }

    public void SaveGroup(Guid id,string name,string[] members,Guid? profileId,bool shared,long allowance,
        int day,bool carry,DateTime now)
    {
        name = name.Trim();
        if (id==Guid.Empty || name.Length is 0 or >60 || name.Any(char.IsControl) ||
            Groups.Any(g=>g.Id!=id && g.Name.Equals(name,StringComparison.OrdinalIgnoreCase)) ||
            day is <1 or >31 || allowance<0 || shared && allowance==0 ||
            profileId.HasValue && !Profiles.Any(p=>p.Id==profileId)) throw new ArgumentException("Invalid or duplicate group.");
        var selected = new HashSet<string>(members,StringComparer.OrdinalIgnoreCase);
        var i=Groups.FindIndex(g=>g.Id==id);
        var previous = i<0 ? new DeviceGroup(id,name,[],null,false,0,day) : Groups[i].Charge(now,0);
        var updated = previous with { Name=name, Members=selected.ToArray(), ProfileId=profileId, Shared=shared,
            Allowance=allowance, RenewalDay=day, CarryOver=carry, Carried=carry ? previous.Carried : 0 };
        // A new renewal day changes the next boundary without clearing present debt.
        updated = updated with { Cycle=updated.CycleStart(now) };
        for (int j=0;j<Groups.Count;j++)
            if (j!=i && Groups[j].Members.Any(selected.Contains))
                Groups[j]=Groups[j] with { Members=Groups[j].Members.Where(m=>!selected.Contains(m)).ToArray() };
        if(i<0) Groups.Add(updated); else Groups[i]=updated;
    }

    public void Validate(Func<string,bool> validMember,DateTime today)
    {
        if (Groups.Count>1000 || Profiles.Count>1000 || Profiles.Select(p=>p.Id).Distinct().Count()!=Profiles.Count ||
            Groups.Select(g=>g.Id).Distinct().Count()!=Groups.Count) throw new InvalidDataException("Invalid group or profile IDs.");
        var validated=new GroupPolicies();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in Profiles) validated.SaveProfile(profile);
        foreach (var group in Groups)
        {
            if (group.Used<0 || group.Extra<0 || group.Carried<0 || group.Cycle>today.Date ||
                group.Members.Any(m=>!validMember(m) || !seen.Add(m)))
                throw new InvalidDataException("Invalid usage or duplicate member.");
            validated.SaveGroup(group.Id,group.Name,group.Members,group.ProfileId,group.Shared,group.Allowance,
                group.RenewalDay,group.CarryOver,today);
        }
    }

    public void RemoveMember(string? mac)
    {
        for (int i=0;i<Groups.Count;i++)
            Groups[i]=Groups[i] with { Members=mac==null ? [] :
                Groups[i].Members.Where(m=>!string.Equals(m,mac,StringComparison.OrdinalIgnoreCase)).ToArray() };
    }

    public bool Accrue(DateTime now,IReadOnlyList<TrafficSample> samples)
    {
        if (Groups.Count==0) return false;
        var usage=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
        foreach (var sample in samples)
        {
            var total=usage.GetValueOrDefault(sample.DeviceKey);
            total = Math.Min(long.MaxValue-total,Math.Max(0,sample.BytesReceived))+total;
            usage[sample.DeviceKey]=Math.Min(long.MaxValue-total,Math.Max(0,sample.BytesSent))+total;
        }
        bool changed=false;
        for(int i=0;i<Groups.Count;i++)
        {
            var original=Groups[i];
            var updated=original.Charge(now,0);
            foreach (var mac in updated.Members)
                if (usage.TryGetValue(mac,out long bytes) && bytes>0) updated=updated.Charge(now,bytes);
            if (original==updated) continue;
            Groups[i]=updated;
            changed=true;
        }
        return changed;
    }

    internal EffectiveAccess Resolve(DeviceTrafficSnapshot device)
    {
        var group=For(device.DeviceKey);
        var profile=group?.ProfileId is Guid id ? Profiles.Find(p=>p.Id==id) : null;
        var reason = !device.InternetEnabled ? "manual" : device.QuotaExceeded ? "individual" :
            group?.Spent==true ? "shared" : "allowed";
        static double Min(double a,double b) => a==0 || b==0 ? Math.Max(a,b) : Math.Min(a,b);
        return new(reason=="allowed",Min(device.DownloadLimitMbps,profile?.Down??0),
            Min(device.UploadLimitMbps,profile?.Up??0),reason);
    }
}

// The packet backend shares a single counter across all members, including uploads
// and downloads. The crossing frame is accounted for, as with individual quotas.
internal sealed class SharedAllowance(long limit,long baseline)
{
    private long _used=baseline;
    internal long Used => Interlocked.Read(ref _used);
    internal bool Spent => Used>=limit;
    internal bool TryCharge(long bytes,out bool crossed)
    {
        crossed=false;
        while (true)
        {
            var previous=Used;
            if (previous>=limit) return false;
            var current=previous+Math.Min(Math.Max(0,bytes),long.MaxValue-previous);
            if (Interlocked.CompareExchange(ref _used,current,previous)!=previous) continue;
            crossed=current>=limit;
            return true;
        }
    }
}
