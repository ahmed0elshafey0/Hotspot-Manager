using System.Windows;
using HotspotManager.Services;

namespace HotspotManager;

public partial class RenameDeviceWindow : Window
{
    public string DeviceName => NameBox.Text.Trim();

    public RenameDeviceWindow(string macAddress, string currentName)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowTitleBarTheme.Apply(this);
        FlowDirection = UiLanguage.Current.Direction;
        MacText.Text = UiLanguage.Display($"MAC address: {macAddress}");
        NameBox.Text = currentName;
        NameBox.SelectAll();
        NameBox.Focus();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text) || NameBox.Text.Trim().Length > 60)
        {
            ThemedMessageDialog.Show("Enter a name between 1 and 60 characters.", "Invalid device name", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
