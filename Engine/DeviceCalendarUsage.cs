namespace HotspotManager.Engine;

/// <summary>Local calendar totals accrue even when no quota is selected.</summary>
public sealed class DeviceCalendarUsage
{
    public DateTime Day { get; set; }
    public Dictionary<string, long> Daily { get; set; } = new();
    public Dictionary<string, long> Weekly { get; set; } = new();
    public Dictionary<string, long> Monthly { get; set; } = new();

    public static DateTime Monday(DateTime date) => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
    public static DateTime MonthStart(DateTime date) => date.Date.AddDays(1 - date.Day);

    public bool Advance(DateTime now)
    {
        if (Day == now.Date) return false;
        Daily.Clear();
        if (Monday(Day) != Monday(now)) Weekly.Clear();
        if (MonthStart(Day) != MonthStart(now)) Monthly.Clear();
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
        Daily.Remove(mac);
        Weekly.Remove(mac);
        Monthly.Remove(mac);
    }
}
