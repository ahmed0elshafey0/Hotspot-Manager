namespace HotspotManager.Engine;

// All mutation is serialized by the host policy dispatcher.
public sealed record BandwidthProfile(Guid Id, string Name, double Down, double Up);
public sealed record DeviceGroup(Guid Id, string Name, string[] Members, Guid? ProfileId,
    bool Shared, long Allowance, int RenewalDay, long Used = 0, DateTime Cycle = default,
    long Extra = 0, bool CarryOver = false, long Carried = 0,
    bool ShareSpeed = false, double AfterDown = 1, double AfterUp = 0.5,
    Dictionary<string,long>? Contributions = null, Guid ResetId = default)
{
    public long AvailableBytes => Add(Add(Allowance, Extra), Carried);
    public bool Spent => Shared && Used >= AvailableBytes;
    private static long Add(long a,long b) => Math.Min(long.MaxValue - b, a) + b;

    internal static double LowerLimit(double a, double b) =>
        a == 0 || b == 0 ? Math.Max(a, b) : Math.Min(a, b);

    // The UI, individual policer and shared WAN bucket must agree even when
    // a profile is unlimited in just one direction.
    internal (double Down, double Up) Limits(BandwidthProfile? profile)
    {
        var down = profile?.Down ?? 0;
        var up = profile?.Up ?? 0;
        return Spent ? (LowerLimit(down, AfterDown), LowerLimit(up, AfterUp)) : (down, up);
    }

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
            current = this with { Used = 0, Extra = 0, Carried = carry, Cycle = start, Contributions = new() };
        }
        return bytes <= 0 ? current : current with { Used = Add(current.Used,bytes) };
    }
}

internal readonly record struct EffectiveAccess(bool Allowed, double Down, double Up, string Reason);

public sealed record GroupCycle(long Used,long Extra,long Carried,Dictionary<string,long>? Contributions);

public sealed class GroupPolicies
{
    public Dictionary<string,GroupCycle> History { get; set; }=new();

    private DeviceGroup SelectCycle(DeviceGroup group,DateTime now)
    {
        var start=group.CycleStart(now);
        if(group.Cycle==default || group.Cycle==start) return group.Charge(now,0);
        string Key(DateTime date)=>$"{group.Id:N}/{group.RenewalDay}/{date.Ticks}";
        History[Key(group.Cycle)]=new(group.Used,group.Extra,group.Carried,group.Contributions);
        if(History.Remove(Key(start),out var saved))
            return group with { Cycle=start,Used=saved.Used,Extra=saved.Extra,Carried=saved.Carried,Contributions=saved.Contributions };
        return start>group.Cycle ? group.Charge(now,0) :
            group with { Cycle=start,Used=0,Carried=0,Extra=0,Contributions=new() };
    }

    public List<DeviceGroup> Groups { get; set; } = [];
    public List<BandwidthProfile> Profiles { get; set; } = [];

    public DeviceGroup? For(string mac) => Groups.Find(g => g.Members.Contains(mac,StringComparer.OrdinalIgnoreCase));

    internal void DeleteUnusedProfile(Guid id)
    {
        if (Groups.Any(g => g.ProfileId == id) || Profiles.RemoveAll(p => p.Id == id) != 1)
            throw new InvalidOperationException("Select an unused speed profile.");
    }

    internal void DeleteGroup(Guid id)
    {
        if (Groups.RemoveAll(g => g.Id == id) != 1) throw new InvalidOperationException("Unknown group.");
        foreach (var key in History.Keys.Where(k => k.StartsWith($"{id:N}/", StringComparison.Ordinal)).ToArray())
            History.Remove(key);
    }

    internal void ResetGroup(Guid id)
    {
        int index = Groups.FindIndex(g => g.Id == id);
        if (index < 0) throw new InvalidOperationException("Unknown group.");
        var group = Groups[index];
        Groups[index] = group with
        {
            Used = 0, ResetId = Guid.NewGuid(),
            Contributions = group.Members.ToDictionary(m => m.ToUpperInvariant(), _ => 0L)
        };
    }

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
        int day,bool carry,DateTime now,bool shareSpeed=false,double afterDown=1,double afterUp=0.5)
    {
        name = name.Trim();
        if (id==Guid.Empty || name.Length is 0 or >60 || name.Any(char.IsControl) ||
            Groups.Any(g=>g.Id!=id && g.Name.Equals(name,StringComparison.OrdinalIgnoreCase)) ||
            !(afterDown is >=0.01 and <=10000 && afterUp is >=0.01 and <=10000) ||
            day is <1 or >31 || allowance<0 || shared && allowance==0 ||
            profileId.HasValue && !Profiles.Any(p=>p.Id==profileId)) throw new ArgumentException("Invalid or duplicate group.");
        var selected = new HashSet<string>(members,StringComparer.OrdinalIgnoreCase);
        var i=Groups.FindIndex(g=>g.Id==id);
        var previous = i<0 ? new DeviceGroup(id,name,[],null,false,0,day) : SelectCycle(Groups[i],now);
        var updated = previous with { Name=name, Members=selected.ToArray(), ProfileId=profileId, Shared=shared,
            ShareSpeed=shareSpeed, AfterDown=afterDown, AfterUp=afterUp,
            Contributions=day==previous.RenewalDay ? previous.Contributions : null,
            Allowance=allowance, RenewalDay=day, CarryOver=carry, Carried=carry ? previous.Carried : 0 };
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
            if (group.Used<0 || group.Extra<0 || group.Carried<0 || group.Contributions?.Values.Any(v=>v<0)==true ||
                group.Members.Any(m=>!validMember(m) || !seen.Add(m)))
                throw new InvalidDataException("Invalid usage or duplicate member.");
            validated.SaveGroup(group.Id,group.Name,group.Members,group.ProfileId,group.Shared,group.Allowance,
                group.RenewalDay,group.CarryOver,today,group.ShareSpeed,group.AfterDown,group.AfterUp);
        }
    }

    public void RemoveMember(string? mac)
    {
        foreach(var cycle in History.Values)
            if(mac==null) cycle.Contributions?.Clear(); else cycle.Contributions?.Remove(mac.ToUpperInvariant());
        for (int i=0;i<Groups.Count;i++)
            Groups[i]=Groups[i] with { Members=mac==null ? [] :
                Groups[i].Members.Where(m=>!string.Equals(m,mac,StringComparison.OrdinalIgnoreCase)).ToArray() };
    }

    // Seed new members once. Existing contributions survive explicit group resets
    // and routine edits, even when older report rows have been purged.
    internal void Reconcile(Func<DateTime,IReadOnlyDictionary<string,long>> totals)
    {
        for (int i=0;i<Groups.Count;i++)
        {
            var g=Groups[i];
            var entries=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
            IReadOnlyDictionary<string,long>? history=null;
            long used=0;
            foreach(var member in g.Members)
            {
                var key=member.ToUpperInvariant();
                if (g.Contributions==null || !g.Contributions.TryGetValue(key,out var bytes))
                    bytes=(history??=totals(g.Cycle)).GetValueOrDefault(key);
                entries[key]=Math.Max(0,bytes);
                used+=Math.Min(long.MaxValue-used,entries[key]);
            }
            Groups[i]=g with { Contributions=entries,Used=used };
        }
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
            var updated=SelectCycle(original,now);
            foreach (var mac in updated.Members)
                if (usage.TryGetValue(mac,out long bytes) && bytes>0)
                {
                    if(updated.Contributions is { } entries)
                    {
                        var key=mac.ToUpperInvariant();
                        var prior=entries.GetValueOrDefault(key);
                        entries[key]=prior+Math.Min(long.MaxValue-prior,bytes);
                    }
                    updated=updated.Charge(now,bytes);
                }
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
        var (down, up) = group?.Limits(profile) ?? (0d, 0d);
        return new(reason is "allowed" or "shared", DeviceGroup.LowerLimit(device.DownloadLimitMbps,down),
            DeviceGroup.LowerLimit(device.UploadLimitMbps,up),reason);
    }
}
