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
        ("OnlineInk", 0x007534),
        ("OfflineInk", 0xC41920),
        ("SuccessBrush", 0x316749),
        ("WarningBrush", 0x2E4F4F),
        ("MatchTextBrush", 0x994800),
        ("ObservationBrush", 0x595E64),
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
        ("UploadBrush", 0xAD6046),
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

    private static int Resolve(string key, int original, string theme)
    {
        if (theme == "redwood")
            return key switch
            {
                "RailBrush" or "HeroBrush" or "TextBrush" or "AccentBrush" or "StrongEdgeBrush" => 0x312D2A,
                "PageBrush" or "WarningSurfaceBrush" => 0xF5F4F2,
                "PanelBrush" or "AlternateBrush" or "ChartSurfaceBrush" or "OnFillBrush" or
                    "HeroInkBrush" or "NavInkBrush" or "OnRedBrush" => 0xFFFFFF,
                "SelectedBrush" or "RaisedBrush" => 0xEBE9E6,
                "EdgeBrush" or "LineBrush" => 0xD5D1CD,
                "NavActiveBrush" => 0x564F49,
                "IconSurfaceBrush" => 0xC74634,
                "BodyBrush" or "MutedBrush" or "DisabledBrush" => 0x514C47,
                "LinkBrush" or "FocusBrush" or "DownloadBrush" => 0x00688C,
                "PositiveBrush" or "SuccessBrush" => 0x436D49,
                "UploadBrush" => 0xC3782D,
                _ => original
            };
        if (theme == "blue")
            return original switch
            {
                0xC0E1D2 when key is "LineBrush" or "EdgeBrush" => 0xCEDDE7,
                0xC0E1D2 => 0xDCE8F1,
                0xE5EEE4 => 0xEDF3F7,
                0xF6F4E8 => 0xF8FAFC,
                0x2C3333 => 0x05131F,
                0x2E4F4F when key is "BodyBrush" or "MutedBrush" or "DisabledBrush" or "LinkBrush" => 0x36566D,
                0x2E4F4F => 0x365F7D,
                0x0E8388 => 0x3976A6,
                _ => original
            };
        if (theme != "dark") return original;
        return key switch
        {
            "PageBrush" or "RailBrush" or "ChartSurfaceBrush" => 0x1A1A1A,
            "PanelBrush" or "AlternateBrush" or "ErrorSurfaceBrush" => 0x232323,
            "RaisedBrush" or "SelectedBrush" or "WarningSurfaceBrush" => 0x303E49,
            "LineBrush" or "EdgeBrush" => 0x40474D,
            "AccentBrush" or "NavActiveBrush" or "PositiveBrush" or "IconSurfaceBrush" => 0x4688BD,
            "HeroBrush" => 0x234464,
            "OnFillBrush" or "NavInkBrush" => 0x030B12,
            "BodyBrush" or "MutedBrush" or "DisabledBrush" => 0xCBD8E3,
            "StrongEdgeBrush" or "LinkBrush" or "FocusBrush" or "DownloadBrush" => 0x8BC9FF,
            "OnlineInk" => 0x28E66E,
            "OfflineInk" => 0xFF6060,
            "SuccessBrush" => 0x87DDB4,
            "OnRedBrush" => 0xFFFFFF,
            "MatchTextBrush" => 0xFFBD73,
            "ObservationBrush" => 0xC2CBD1,
            "DangerBrush" or "UploadBrush" or "SeriesGoldBrush" => 0xFF94A8,
            "NegativeBrush" or "CautionBrush" or "ResetBrush" => original,
            _ => 0xF0F5F9
        };
    }

    private static Color ToColor(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    public static bool Redwood { get; private set; }

    public static void Initialize(string theme = "redwood")
    {
        var resources = Application.Current.Resources;
        Redwood = theme == "redwood";
        resources["RailMargin"] = Redwood ? new System.Windows.Thickness(0) : new System.Windows.Thickness(12,12,0,12);
        resources["RailRadius"] = new System.Windows.CornerRadius(Redwood ? 0 : 22);
        resources["RailPadding"] = Redwood ? new System.Windows.Thickness(0,20,0,0) : new System.Windows.Thickness(12,20,12,20);
        resources["BrandMargin"] = new System.Windows.Thickness(Redwood ? 16 : 5,0,Redwood ? 16 : 5,22);
        resources["ArrowRadius"] = new System.Windows.CornerRadius(0, Redwood ? 4 : 8, Redwood ? 4 : 8, 0);
        resources["MenuPadding"] = new System.Windows.Thickness(Redwood ? 17 : 11,12,11,12);
        resources["WoodDetail"] = Redwood ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        resources["MenuInk"] = new SolidColorBrush(Redwood ? Color.FromRgb(250,248,245) : ToColor(Resolve("BodyBrush", 0x2E4F4F, theme)));
        resources["MenuHover"] = new SolidColorBrush(Redwood ? Color.FromRgb(68,63,59) : ToColor(Resolve("PageBrush", 0xE5EEE4, theme)));
        foreach (var radius in new[] { 8, 10, 11, 12, 13, 14, 16, 18, 19 })
            resources["Radius" + radius] = new System.Windows.CornerRadius(Redwood ? (radius >= 14 ? 6 : 4) : radius);
        resources["RuleInkColor"] = theme == "dark" ? Color.FromRgb(135, 221, 180) : Color.FromRgb(73, 118, 93);
        foreach (var (key, original) in Palette)
        {
            var rgb = Resolve(key, original, theme);
            var color = ToColor(rgb);
            resources[key + "Color"] = color;
            if (resources[key] is SolidColorBrush brush && !brush.IsFrozen)
                brush.Color = color;
            else
                resources[key] = new SolidColorBrush(color);
        }
    }
}
