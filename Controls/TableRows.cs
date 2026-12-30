using System.Collections;
using System.Windows.Controls;

namespace HotspotManager.Controls;

internal static class TableRows
{
    // Replacing ItemsSource clears WPF's view ordering and column arrows.
    internal static void Replace(DataGrid table, IEnumerable rows)
    {
        var order = table.Items.SortDescriptions.ToArray();
        var arrows = table.Columns.Select(c => c.SortDirection).ToArray();
        table.ItemsSource = rows;
        if (order.Length == 0 || !table.Items.CanSort) return;
        using (table.Items.DeferRefresh())
        {
            table.Items.SortDescriptions.Clear();
            foreach (var sort in order) table.Items.SortDescriptions.Add(sort);
        }
        for (var i = 0; i < arrows.Length; i++) table.Columns[i].SortDirection = arrows[i];
    }

    internal static void ResetOnLeave(DataGrid table)
    {
        var defaults = table.Items.SortDescriptions.ToArray();
        table.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is not false || !table.Items.CanSort ||
                table.Columns.All(c => c.SortDirection == null)) return;
            using (table.Items.DeferRefresh())
            {
                table.Items.SortDescriptions.Clear();
                foreach (var sort in defaults) table.Items.SortDescriptions.Add(sort);
            }
            foreach (var column in table.Columns) column.SortDirection = null;
        };
    }
}
