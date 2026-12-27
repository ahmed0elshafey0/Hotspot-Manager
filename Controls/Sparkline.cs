using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace HotspotManager.Controls;

/// <summary>A compact, dependency-free WPF sparkline used for the last-minute traffic history.</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(ObservableCollection<double>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, OnValuesChanged));

    public ObservableCollection<double>? Values
    {
        get => (ObservableCollection<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    private static void OnValuesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (Sparkline)d;
        if (e.OldValue is ObservableCollection<double> oldValues)
            oldValues.CollectionChanged -= control.Values_CollectionChanged;
        if (e.NewValue is ObservableCollection<double> newValues)
            newValues.CollectionChanged += control.Values_CollectionChanged;
        control.InvalidateVisual();
    }

    private void Values_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var values = Values;
        if (values == null || values.Count < 2 || ActualWidth < 4 || ActualHeight < 4) return;

        var snapshot = values.ToArray();
        var max = snapshot.Max();
        if (max <= 0) return;
        var width = ActualWidth - 2;
        var height = ActualHeight - 4;
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            for (var i = 0; i < snapshot.Length; i++)
            {
                var x = 1 + width * i / (snapshot.Length - 1.0);
                var y = ActualHeight - 2 - Math.Clamp(snapshot[i] / max, 0, 1) * height;
                if (i == 0) context.BeginFigure(new Point(x, y), false, false);
                else context.LineTo(new Point(x, y), true, false);
            }
        }
        geometry.Freeze();
        var pen = new Pen(HotspotManager.Services.ThemeService.Brush("DownloadBrush"), 1.8);
        pen.LineJoin = PenLineJoin.Round;
        drawingContext.DrawGeometry(null, pen, geometry);
    }
}
