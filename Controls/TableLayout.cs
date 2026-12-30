using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace HotspotManager.Controls;

// Empty and grouped WPF grids can retain the last hidden tab's viewport.
// Keep proportions separately and distribute the measured space, including
// after a vertical scrollbar appears or the user resizes a column.
internal sealed class TableLayout
{
    private readonly DataGrid _table;
    private readonly Dictionary<DataGridColumn, double> _weights;
    private ScrollViewer? _viewer;
    private bool _queued;
    private bool _dragging;
    private bool _fitting;

    internal TableLayout(DataGrid table)
    {
        _table = table;
        _weights = table.Columns.ToDictionary(c => c, c => c.Width.Value);
        table.Loaded += (_, _) => { _viewer = FindViewer(table); QueueFit(); };
        table.SizeChanged += (_, _) => QueueFit();
        table.IsVisibleChanged += (_, _) => QueueFit();
        table.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
        {
            if (e.ViewportWidthChange != 0 || e.ExtentWidthChange != 0) QueueFit();
        }), true);
        table.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, e) =>
            _dragging = IsDivider(e.OriginalSource)), true);
        table.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) =>
        {
            if (!_dragging) return;
            _dragging = false;
            var columns = Visible();
            var total = columns.Sum(c => c.ActualWidth);
            if (total > 0)
            {
                var factor = columns.Sum(Weight) / total;
                foreach (var column in columns) _weights[column] = column.ActualWidth * factor;
            }
            QueueFit();
        }), true);
    }

    private static bool IsDivider(object source) => source is System.Windows.Controls.Primitives.Thumb { Name: "PART_LeftHeaderGripper" or "PART_RightHeaderGripper" };
    internal double Weight(DataGridColumn c) => _weights[c];
    private DataGridColumn[] Visible() => _table.Columns.Where(c => c.Visibility == Visibility.Visible).ToArray();

    private static ScrollViewer? FindViewer(DependencyObject root)
    {
        if (root is ScrollViewer viewer) return viewer;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (FindViewer(VisualTreeHelper.GetChild(root, i)) is { } child) return child;
        return null;
    }

    internal void QueueFit()
    {
        if (_queued || _fitting || _dragging || !_table.IsVisible) return;
        _queued = true;
        _table.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            _queued = false;
            if (_dragging || !_table.IsVisible) return;
            _viewer ??= FindViewer(_table);
            if (_viewer is not { ViewportWidth: > 1 }) return;
            _fitting = true;
            try { Fit(_viewer.ViewportWidth); }
            finally { _fitting = false; }
        }));
    }

    private void Fit(double viewport)
    {
        var columns = Visible();
        if (columns.Length == 0) return;
        var remaining = columns.ToList();
        var space = viewport;
        var widths = new Dictionary<DataGridColumn, double>();
        while (remaining.Count > 0)
        {
            var unit = space / remaining.Sum(Weight);
            var fixedColumn = remaining.FirstOrDefault(c => Weight(c) * unit < c.MinWidth);
            if (fixedColumn == null)
            {
                foreach (var c in remaining) widths[c] = Weight(c) * unit;
                break;
            }
            widths[fixedColumn] = fixedColumn.MinWidth;
            space -= fixedColumn.MinWidth;
            remaining.Remove(fixedColumn);
        }
        var scale = VisualTreeHelper.GetDpi(_table).DpiScaleX;
        double edge = 0, used = 0;
        foreach (var column in columns.OrderBy(c => c.DisplayIndex))
        {
            edge += widths[column];
            var width = Math.Max(column.MinWidth, Math.Round(edge * scale) / scale - used);
            used += width;
            if (!column.Width.IsAbsolute || Math.Abs(column.Width.Value - width) > 0.01)
                column.Width = new DataGridLength(width);
        }
    }
}
