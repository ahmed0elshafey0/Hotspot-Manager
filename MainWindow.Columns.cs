using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Controls;

namespace HotspotManager;

public partial class MainWindow
{
    private sealed record ColumnPreference(int Order, double? Width, double? Weight = null);

    private readonly Dictionary<DataGrid, Controls.TableLayout> _layouts = new();

    private DataGrid[] ManagedGrids() =>
    [
        WebsiteBlockRulesGrid, DeviceGroupList, PolicyList, AllDevicesGrid, DevicesGrid, HomeConnectedDevicesGrid,
        SessionsReportGrid, EventsReportGrid, SiteVisitsReportGrid, QuotaAlertsReportGrid,
        UsageByDeviceReportGrid, TopDomainsReportGrid
    ];

    private string ColumnPath => Path.Combine(Path.GetDirectoryName(_engineSettingsPath)!, "columns.json");

    private void SaveColumns()
    {
        try
        {
            var preferences = ManagedGrids().ToDictionary(g => g.Name, g => g.Columns.Select(c =>
                new ColumnPreference(_mirroredColumns ? g.Columns.Count-1-c.DisplayIndex : c.DisplayIndex,
                    null, _layouts[g].Weight(c))).ToArray());
            Directory.CreateDirectory(Path.GetDirectoryName(ColumnPath)!);
            File.WriteAllText(ColumnPath+".tmp", JsonSerializer.Serialize(preferences));
            File.Move(ColumnPath+".tmp",ColumnPath,true);
        }
        catch (Exception ex) { Trace.TraceWarning("Column settings: " + ex.Message); }
    }

    private void RestoreColumns()
    {
        if (!File.Exists(ColumnPath)) return;
        try
        {
            var saved = JsonSerializer.Deserialize<Dictionary<string, ColumnPreference[]>>(File.ReadAllText(ColumnPath));
            if (saved == null) return;
            foreach (var grid in ManagedGrids())
            {
                if (!saved.TryGetValue(grid.Name, out var columns) || columns == null) continue;
                if (grid == SiteVisitsReportGrid && columns.Length == 6 && grid.Columns.Count == 8)
                    columns = [..columns, new ColumnPreference(6,null)];
                if (columns.Length+1 == grid.Columns.Count && columns.All(c=>c!=null))
                {
                    var domain = grid.Columns.ToList().FindIndex(c => c.SortMemberPath=="Domain");
                    if (domain > 0)
                    {
                        var index = domain-1;
                        var order = columns[index].Order;
                        var migrated = columns.Select(c => c.Order < order ? c : c with { Order=c.Order+1 }).ToList();
                        migrated.Insert(index,new ColumnPreference(order,null));
                        columns=migrated.ToArray();
                    }
                }
                if (columns.Length != grid.Columns.Count ||
                    columns.Any(c => c == null) || !columns.Select(c=>c.Order).Order().SequenceEqual(Enumerable.Range(0,columns.Length))) continue;
                var ordered = grid.Columns.Zip(columns).OrderBy(pair=>_mirroredColumns ? -pair.Second.Order : pair.Second.Order).ToArray();
                for (var i=0;i<ordered.Length;i++)
                {
                    var (column, preference)=ordered[i];
                    column.DisplayIndex=i;
                    // Legacy pixel widths become relative weights alongside untouched star columns.
                    var weight = preference.Weight ?? preference.Width / 100;
                    if (weight is > 0 and <= 100)
                        column.Width = new DataGridLength(weight.Value, DataGridLengthUnitType.Star);
                }
            }
        }
        catch (Exception ex) { Trace.TraceWarning("Column settings: " + ex.Message); }
    }
}
