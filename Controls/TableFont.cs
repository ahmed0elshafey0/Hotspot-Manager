using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace HotspotManager.Controls;

// Scale against the actual viewport, including tables in side-by-side panels.
public sealed class TableFont : IValueConverter, IMultiValueConverter
{
    public object Convert(object value, Type target, object parameter, CultureInfo culture)
    {
        var max = double.Parse((string)parameter, CultureInfo.InvariantCulture);
        return value is double width && width > 0 ? Math.Clamp(9 + width / 220, 10.5, max) : max;
    }

    public object Convert(object[] values, Type target, object parameter, CultureInfo culture)
    {
        if (values is not [double width, string text, double size, System.Windows.Controls.TextBlock label] ||
            width <= 0 || string.IsNullOrEmpty(text)) return DependencyProperty.UnsetValue;
        var typeface = new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch);
        var measured = new FormattedText(text, culture, label.FlowDirection, typeface, size, System.Windows.Media.Brushes.Black,
            VisualTreeHelper.GetDpi(label).PixelsPerDip).WidthIncludingTrailingWhitespace;
        return Math.Clamp(size * (width - 2) / Math.Max(1, measured), 9, Math.Max(9, size));
    }

    public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) => throw new NotSupportedException();
    public object[] ConvertBack(object value, Type[] targets, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
