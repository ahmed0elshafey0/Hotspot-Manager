using System.IO;
using System.Windows.Media;
using Application = System.Windows.Application;
using Color = System.Windows.Media.Color;

namespace HotspotManager.Services;

internal static class ThemeService
{
    private static readonly string Preference = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HotspotManager", "theme.txt");
    private static readonly (string Key, int Dark, int Light)[] Palette =
    {
        ("PageBrush", 0x2C3333, 0xE5EEE4),
        ("PanelBrush", 0x2E4F4F, 0xF6F4E8),
        ("RaisedBrush", 0x2C3333, 0xC0E1D2),
        ("AlternateBrush", 0x2E4F4F, 0xF6F4E8),
        ("SelectedBrush", 0x0E8388, 0xC0E1D2),
        ("LineBrush", 0x2E4F4F, 0xC0E1D2),
        ("EdgeBrush", 0x2C3333, 0xC0E1D2),
        ("StrongEdgeBrush", 0x0E8388, 0x2E4F4F),
        ("TextBrush", 0xE5EEE4, 0x2C3333),
        ("BodyBrush", 0xCBE4DE, 0x2E4F4F),
        ("MutedBrush", 0xCBE4DE, 0x2E4F4F),
        ("DisabledBrush", 0xC0E1D2, 0x2E4F4F),
        ("AccentBrush", 0x0E8388, 0x2E4F4F),
        ("FocusBrush", 0xC0E1D2, 0x0E8388),
        ("LinkBrush", 0xC0E1D2, 0x2E4F4F),
        ("SuccessBrush", 0xC0E1D2, 0x2E4F4F),
        ("WarningBrush", 0xDC9B9B, 0x2E4F4F),
        ("DangerBrush", 0xDC9B9B, 0xAE445A),
        ("VioletBrush", 0xCBE4DE, 0x2E4F4F),
        ("ErrorSurfaceBrush", 0x2C3333, 0xF6F4E8),
        ("WarningSurfaceBrush", 0x2C3333, 0xE5EEE4),
        ("PositiveBrush", 0x0E8388, 0x2E4F4F),
        ("NegativeBrush", 0xAE445A, 0xAE445A),
        ("CautionBrush", 0xAE445A, 0xAE445A),
        ("OnFillBrush", 0xFFFFFF, 0xF6F4E8),
        ("DownloadBrush", 0xC0E1D2, 0x0E8388),
        ("UploadBrush", 0xDC9B9B, 0xDC9B9B),
        ("SeriesPurpleBrush", 0x0E8388, 0x2C3333),
        ("SeriesGoldBrush", 0xF6F4E8, 0xAE445A),
        ("SeriesRoseBrush", 0xCBE4DE, 0x2E4F4F),
        ("IconSurfaceBrush", 0x0E8388, 0x2E4F4F),
        ("RailBrush", 0x2E4F4F, 0xC0E1D2),
        ("NavActiveBrush", 0xCBE4DE, 0x2E4F4F),
        ("NavInkBrush", 0x2C3333, 0xF6F4E8),
        ("HeroBrush", 0xCBE4DE, 0x2E4F4F),
        ("HeroInkBrush", 0x2C3333, 0xF6F4E8),
        ("ChartSurfaceBrush", 0x2C3333, 0xF6F4E8),
    };

    public static bool IsLight { get; private set; }
    public static SolidColorBrush Brush(string key) => (SolidColorBrush)Application.Current.Resources[key];

    public static void Initialize()
    {
        bool light = false;
        try { light = File.ReadAllText(Preference).Trim() == "Light"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        Apply(light);
    }

    public static void Toggle()
    {
        Apply(!IsLight);
        Directory.CreateDirectory(Path.GetDirectoryName(Preference)!);
        File.WriteAllText(Preference, IsLight ? "Light" : "Dark");
    }

    private static void Apply(bool light)
    {
        IsLight = light;
        var resources = Application.Current.Resources;
        foreach (var (key, darkRgb, lightRgb) in Palette)
        {
            var rgb = light ? lightRgb : darkRgb;
            var color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            resources[key + "Color"] = color;
            if (resources[key] is SolidColorBrush brush && !brush.IsFrozen)
                brush.Color = color;
            else
                resources[key] = new SolidColorBrush(color);
        }
    }
}
