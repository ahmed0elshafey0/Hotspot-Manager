using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using HotspotManager.Services;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace HotspotManager.Controls;

/// A toolbar disclosure. Closing it also removes the hidden text filter.
public sealed class InlineTool : ToggleButton
{
    public string? PeerName { get; set; }
    public string PanelName { get; set; } = "";
    public string InputName { get; set; } = "";

    protected override void OnToggle() => SetOpen(IsChecked != true);

    internal void SetOpen(bool open, bool focus = true)
    {
        if (FindName(PanelName) is not FrameworkElement panel ||
            FindName(InputName) is not FrameworkElement input) return;

        if (open && PeerName != null && FindName(PeerName) is InlineTool { IsChecked: true } peer)
            peer.SetOpen(false);
        IsChecked = open;
        if (!open)
        {
            if (input is TextBox text) text.Clear();
            if (input is ComboBox picker)
            {
                picker.IsDropDownOpen = false;
                picker.Text = "";
                // Filtering an editable picker may have reopened the popup.
                picker.IsDropDownOpen = false;
            }
        }
        panel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (!open || !focus) return;
        Dispatcher.InvokeAsync(() =>
        {
            if (!input.IsVisible) return;
            Keyboard.Focus(input);
            if (input is ComboBox combo && combo.Template?.FindName("PART_EditableTextBox", combo) is TextBox edit)
                DevicePickerBehavior.Open(combo, edit);
        }, System.Windows.Threading.DispatcherPriority.Input);
    }
}
