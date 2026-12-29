using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ComboBox = System.Windows.Controls.ComboBox;

namespace HotspotManager;

public partial class MainWindow
{
    // WPF consumes the wheel even on non-scrolling lists. Delegate to the
    // nearest ancestor with space left, keeping native wheel speed and units.
    private void RouteWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta == 0 || Keyboard.Modifiers != ModifierKeys.None) return;
        bool delegateWheel = false;
        for (var node = e.OriginalSource as DependencyObject; node != null;
             node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node == ThemeSelector) delegateWheel = true;
            if (node is ComboBox combo)
            {
                if (combo.IsDropDownOpen) return;
                delegateWheel = true;
            }
            if (node is not ScrollViewer viewer) continue;
            if (viewer.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled &&
                (e.Delta > 0 ? viewer.VerticalOffset > 0 : viewer.VerticalOffset < viewer.ScrollableHeight))
            {
                if (delegateWheel)
                {
                    e.Handled = true;
                    viewer.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                        { RoutedEvent = Mouse.MouseWheelEvent, Source = viewer });
                }
                return;
            }
            delegateWheel = true;
        }
    }
}
