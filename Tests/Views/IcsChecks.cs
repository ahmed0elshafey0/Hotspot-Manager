using System.Runtime.InteropServices;
using HotspotManager.Models;
using Ics = HotspotManager.Services.InternetConnectionSharingService;
using Roles = HotspotManager.Services.InternetConnectionSharingService.Roles;

internal static class IcsChecks
{
    private static void Check(bool ok)
    {
        if (!ok) throw new Exception("Unexpected Ethernet ICS state or mutation");
    }

    private static async Task Reject(Func<Task> action)
    {
        try { await action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Unsafe ICS operation accepted");
    }

    public static async Task Run()
    {
        var source = new AdapterRow { Id = Guid.NewGuid().ToString("D"), Name = "WAN" };
        var target = new AdapterRow { Id = Guid.NewGuid().ToString("D"), Name = "LEGION" };
        Check(Ics.LinksUp(source,target,[source.Id,Guid.Parse(target.Id).ToString("B")]));
        Check(!Ics.LinksUp(source,target,[source.Id]));
        Check(!Ics.LinksUp(source,target,[target.Id]));
        Check(!Ics.LinksUp(source,target,[source.Id,Guid.NewGuid().ToString()]));
        Check(!Ics.LinksUp(source,source,[source.Id]));
        Console.WriteLine("Ethernet link loss and replacement checks passed");
        static Ics.ConnectionInfo Card(AdapterRow row, int? role) =>
            new(new object(), Guid.Parse(row.Id).ToString("B"), row.Name, "", role.HasValue, role);
        var wan = Card(source, 0);
        var lan = Card(target, 1);
        Check(Ics.Classify(source, target, [wan, lan]) == Roles.Pair);
        Check(Ics.Classify(source, target, [wan, Card(target, null)]) == Roles.Source);
        Check(Ics.Classify(source, target, [Card(source, null), lan]) == Roles.Target);
        foreach (var invalid in new Ics.ConnectionInfo[][]
        {
            [wan], [lan], [wan, lan, lan], [Card(source, 1), Card(target, 0)],
            [wan, Card(target, 7)], [wan, lan with { SharingType = null }],
            [wan, lan, lan with { Guid = Guid.NewGuid().ToString() }],
            [wan, lan with { Guid = Guid.NewGuid().ToString() }]
        })
            await Reject(() => Task.FromResult(Ics.Classify(source, target, invalid)));

        static Task NoDelay(int _) => Task.CompletedTask;
        foreach (var initial in new[] { Roles.None, Roles.Source, Roles.Target, Roles.Pair })
        {
            var live = initial;
            var changes = new List<Roles>();
            await Ics.EnsurePairAsync(initial, () => live, (before, role, enable) =>
            {
                Check(before == live && enable && !live.HasFlag(role));
                live |= role;
                changes.Add(role);
            }, NoDelay);
            Check(live == Roles.Pair && changes.SequenceEqual(
                new[] { Roles.Source, Roles.Target }.Where(r => !initial.HasFlag(r))));
        }

        int writes = 0, waits = 0;
        await Reject(() => Ics.EnsurePairAsync(Roles.Target, () => Roles.Source, (_, _, _) => writes++, NoDelay));
        Check(writes == 0);
        await Ics.EnsurePairAsync(Roles.None, () => waits < 2 ? Roles.None : Roles.Pair,
            (_, role, enable) => { Check(enable && role == Roles.Source); writes++; },
            ms => { Check(ms == 250); waits++; return Task.CompletedTask; });
        Check(writes == 1 && waits == 2);

        foreach (var initial in new[] { Roles.None, Roles.Source })
        {
            var live = initial;
            var undone = Roles.None;
            await Reject(() => Ics.EnsurePairAsync(initial, () => live, (before, role, enable) =>
            {
                Check(before == live);
                if (role == Roles.Target) throw new InvalidOperationException("Simulated Windows refusal");
                if (enable) live |= role;
                else { live &= ~role; undone |= role; }
            }, NoDelay));
            Check(live == initial && undone == (initial == Roles.None ? Roles.Source : Roles.None));
        }

        // A newly enabled source appears, but the original private role disappears.
        var state = Roles.Target;
        waits = 0;
        await Reject(() => Ics.EnsurePairAsync(Roles.Target, () => state, (_, role, enable) =>
        {
            Check(role == Roles.Source);
            state = enable ? Roles.Source : Roles.None;
        }, _ => { waits++; return Task.CompletedTask; }));
        Check(waits == 16 && state == Roles.None);

        writes = 0;
        await Reject(() => Ics.EnsurePairAsync(Roles.None,
            () => writes == 0 ? Roles.None : throw new InvalidOperationException("Foreign share appeared"),
            (_, _, enable) => { Check(enable); writes++; }, NoDelay));
        Check(writes == 1);
        await CheckNotifications();
        Console.WriteLine("Ethernet ICS partial pair recovery, conflict and rollback checks passed");
    }

    private static async Task CheckNotifications()
    {
        static COMException EventFailure() => new("Simulated event delivery failure", unchecked((int)0x80040201));
        static Task NoDelay(int _) => Task.CompletedTask;
        foreach (var initial in new[] { Roles.None, Roles.Source, Roles.Target })
        {
            var live = initial;
            var pending = Roles.None;
            int attempts = 0;
            await Ics.EnsurePairAsync(initial, () => live, (before, role, enable) =>
            {
                Check(enable && before == live && !live.HasFlag(role));
                attempts++;
                pending = role;
                throw EventFailure();
            }, ms =>
            {
                Check(ms == 250);
                live |= pending;
                return Task.CompletedTask;
            });
            Check(live == Roles.Pair && attempts == (initial == Roles.None ? 2 : 1));
        }

        int writes = 0;
        var state = Roles.Source;
        await Ics.EnsurePairAsync(state, () => state, (before, role, enable) =>
        {
            Check(enable && before == state && role == Roles.Target);
            if (++writes == 1) throw EventFailure();
            state = Roles.Pair;
        }, NoDelay);
        Check(state == Roles.Pair && writes == 2);

        state = Roles.None;
        writes = 0;
        try
        {
            await Ics.EnsurePairAsync(state, () => state, (before, role, enable) =>
            {
                Check(before == state);
                if (role == Roles.Target) { writes++; throw EventFailure(); }
                state = enable ? Roles.Source : Roles.None;
                throw EventFailure();
            }, NoDelay);
            throw new Exception("Unconfirmed ICS start accepted");
        }
        catch (Ics.NotificationFailure ex) { Check(ex.Message.Contains("0x80040201")); }
        Check(state == Roles.None && writes == 2);

        // Neither a different HRESULT nor a conflict can trigger a second enable.
        writes = 0;
        try
        {
            await Ics.EnsurePairAsync(state, () => state, (_, _, _) =>
            {
                writes++;
                throw new COMException("Access denied", unchecked((int)0x80070005));
            }, NoDelay);
            throw new Exception("Access denied ignored");
        }
        catch (COMException ex) { Check(ex.HResult == unchecked((int)0x80070005) && writes == 1); }

        writes = 0;
        await Reject(() => Ics.EnsurePairAsync(state,
            () => writes == 0 ? state : throw new InvalidOperationException("Foreign sharing detected"),
            (_, _, _) => { writes++; throw EventFailure(); }, NoDelay));
        Check(writes == 1);

        int restarts = 0;
        Task Repair() { Check(state == Roles.None); restarts++; return Task.CompletedTask; }
        void Remove(Roles before, Roles role, bool enable)
        {
            Check(before == state && state == role && role == Roles.Target && !enable);
            state = Roles.None;
            throw EventFailure();
        }
        state = Roles.Target;
        await Reject(() => Ics.PrepareRepairAsync(state, () => state, Remove, () => false, Repair, NoDelay));
        await Reject(() => Ics.PrepareRepairAsync(state, () => Roles.Pair, Remove, () => true, Repair, NoDelay));
        await Reject(() => Ics.PrepareRepairAsync(Roles.Pair, () => Roles.Pair, Remove, () => true, Repair, NoDelay));
        await Reject(() => Ics.PrepareRepairAsync(state, () => state, (_, _, _) => throw EventFailure(),
            () => true, Repair, NoDelay));
        Check(restarts == 0 && state == Roles.Target);
        await Ics.PrepareRepairAsync(state, () => state, Remove, () => true, Repair, NoDelay);
        Check(restarts == 1 && state == Roles.None);
        await Reject(() => Ics.PrepareRepairAsync(state, () => state, Remove, () => true,
            () => { state = Roles.Pair; return Task.CompletedTask; }, NoDelay));
        Console.WriteLine("ICS 0x80040201 delivery, retry, rollback and repair safeguards passed");
    }
}
