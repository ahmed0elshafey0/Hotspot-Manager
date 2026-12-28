using System.Windows.Media;
using Application = System.Windows.Application;
using Color = System.Windows.Media.Color;

namespace HotspotManager.Services;

internal static class ThemeService
{
    private static readonly (string Key, int Rgb)[] Palette =
    {
        ("PageBrush", 0xE5EEE4),
        ("PanelBrush", 0xF6F4E8),
        ("RaisedBrush", 0xC0E1D2),
        ("AlternateBrush", 0xF6F4E8),
        ("SelectedBrush", 0xC0E1D2),
        ("LineBrush", 0xC0E1D2),
        ("EdgeBrush", 0xC0E1D2),
        ("StrongEdgeBrush", 0x2E4F4F),
        ("TextBrush", 0x2C3333),
        ("BodyBrush", 0x2E4F4F),
        ("MutedBrush", 0x2E4F4F),
        ("DisabledBrush", 0x2E4F4F),
        ("AccentBrush", 0x2E4F4F),
        ("FocusBrush", 0x0E8388),
        ("LinkBrush", 0x2E4F4F),
        ("SuccessBrush", 0x2E4F4F),
        ("WarningBrush", 0x2E4F4F),
        ("DangerBrush", 0xAE445A),
        ("VioletBrush", 0x2E4F4F),
        ("ErrorSurfaceBrush", 0xF6F4E8),
        ("WarningSurfaceBrush", 0xE5EEE4),
        ("PositiveBrush", 0x2E4F4F),
        ("NegativeBrush", 0xAE445A),
        ("CautionBrush", 0xAE445A),
        ("OnRedBrush", 0xF6F4E8),
        ("OnFillBrush", 0xF6F4E8),
        ("DownloadBrush", 0x0E8388),
        ("UploadBrush", 0xDC9B9B),
        ("SeriesPurpleBrush", 0x2C3333),
        ("SeriesGoldBrush", 0xAE445A),
        ("SeriesRoseBrush", 0x2E4F4F),
        ("IconSurfaceBrush", 0x2E4F4F),
        ("RailBrush", 0xF6F4E8),
        ("NavActiveBrush", 0x2E4F4F),
        ("NavInkBrush", 0xF6F4E8),
        ("HeroBrush", 0x2E4F4F),
        ("HeroInkBrush", 0xF6F4E8),
        ("ChartSurfaceBrush", 0xF6F4E8),
        ("ResetBrush", 0xFA932C),
    };

    public static SolidColorBrush Brush(string key) => (SolidColorBrush)Application.Current.Resources[key];

    // Ignore legacy theme.txt: the application always uses the light palette.
    public static void Initialize()
    {
        var resources = Application.Current.Resources;
        foreach (var (key, rgb) in Palette)
        {
            var color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            resources[key + "Color"] = color;
            if (resources[key] is SolidColorBrush brush && !brush.IsFrozen)
                brush.Color = color;
            else
                resources[key] = new SolidColorBrush(color);
        }
    }
}
