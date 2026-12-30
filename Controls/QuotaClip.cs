using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace HotspotManager.Controls;

// The label spans the entire track. Clip only its white copy to the filled area,
// so even a fill boundary through the middle of a digit remains readable.
public sealed class QuotaClip : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values is not [double width, double height, double value] || value <= 0)
            return Geometry.Empty;
        return new RectangleGeometry(new Rect(0, 0, width * value / 100, height));
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
