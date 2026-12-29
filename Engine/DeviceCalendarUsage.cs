namespace HotspotManager.Engine;

/// <summary>Local calendar totals accrue even when no quota is selected.</summary>
public sealed class DeviceCalendarUsage
{
    public DateTime Day { get; set; }
    public Dictionary<string, long> Daily { get; set; } = new();
    public Dictionary<string, long> Weekly { get; set; } = new();
    public Dictionary<string, long> Monthly { get; set; } = new();

    public Dictionary<string,Dictionary<string,long>> History { get; set; } = new();
    public Dictionary<string,long> MonthTotals { get; set; } = new();

    internal long SwitchTotal(string previous,string current,long bytes)
    {
        MonthTotals[previous]=bytes;
        return MonthTotals.Remove(current,out var saved) ? saved : 0;
    }

    private Dictionary<string,long> Switch(string period,DateTime oldStart,DateTime newStart,Dictionary<string,long> current)
    {
        if (oldStart==newStart) return current;
        if (Day!=default && current.Count>0) History[period+oldStart.Ticks]=current;
        return History.Remove(period+newStart.Ticks,out var previous) ? previous : new();
    }

    public static DateTime Monday(DateTime date) => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
    public static DateTime MonthStart(DateTime date) => date.Date.AddDays(1 - date.Day);

    public bool Advance(DateTime now)
    {
        if (Day == now.Date) return false;
        Daily=Switch("D",Day,now.Date,Daily);
        Weekly=Switch("W",Monday(Day),Monday(now),Weekly);
        Monthly=Switch("M",MonthStart(Day),MonthStart(now),Monthly);
        Day = now.Date;
        return true;
    }

    public Dictionary<string, long> For(string period) => period switch
    {
        "Daily" => Daily,
        "Weekly" => Weekly,
        "Monthly" => Monthly,
        _ => throw new ArgumentOutOfRangeException(nameof(period))
    };

    public void Add(string mac, long bytes)
    {
        if (bytes <= 0) return;
        void AddTo(Dictionary<string, long> counters) =>
            counters[mac] = Math.Min(long.MaxValue - bytes, counters.GetValueOrDefault(mac)) + bytes;
        AddTo(Daily);
        AddTo(Weekly);
        AddTo(Monthly);
    }

    public void Remove(string mac)
    {
        foreach(var archived in History.Values) archived.Remove(mac);
        Daily.Remove(mac);
        Weekly.Remove(mac);
        Monthly.Remove(mac);
    }
}
