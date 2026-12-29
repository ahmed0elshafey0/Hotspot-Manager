using System.Windows.Controls;
using System.Windows.Input;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace HotspotManager.Services;

internal static class DevicePickerBehavior
{
    internal static void Attach(ComboBox picker)
    {
        picker.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (picker.IsDropDownOpen || picker.Template?.FindName("PART_EditableTextBox", picker) is not TextBox input ||
                !input.IsMouseOver) return;
            Open(picker,input);
            e.Handled=true;
        };
    }

    internal static void Open(ComboBox picker,TextBox input)
    {
        picker.IsDropDownOpen=true;
        Keyboard.Focus(input);
        input.SelectAll();
    }
}
