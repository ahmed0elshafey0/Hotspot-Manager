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
        ("PageBrush", 0x202732, 0xE9EEF4),
        ("PanelBrush", 0x28313E, 0xF5F7FA),
        ("RaisedBrush", 0x323E4E, 0xE2E9F1),
        ("AlternateBrush", 0x2C3644, 0xEFF3F7),
        ("SelectedBrush", 0x354961, 0xD6E3F0),
        ("LineBrush", 0x35414F, 0xDCE3ED),
        ("EdgeBrush", 0x435162, 0xC8D3DF),
        ("StrongEdgeBrush", 0x5C6C80, 0xA1B2C4),
        ("TextBrush", 0xD5DDE7, 0x36475D),
        ("BodyBrush", 0xC1CCDA, 0x46596E),
        ("MutedBrush", 0xA7B7CA, 0x53657A),
        ("DisabledBrush", 0x8D9BAE, 0x738399),
        ("AccentBrush", 0x496A95, 0x48688F),
        ("FocusBrush", 0x7093BB, 0x53769F),
        ("LinkBrush", 0xA1C3E8, 0x395F88),
        ("SuccessBrush", 0x91CDB9, 0x326C5C),
        ("WarningBrush", 0xE1BD87, 0x805C2A),
        ("DangerBrush", 0xE6A5AD, 0x984858),
        ("VioletBrush", 0xC2B1E1, 0x715597),
        ("ErrorSurfaceBrush", 0x49353F, 0xF3E5E9),
        ("WarningSurfaceBrush", 0x433C33, 0xF4ECDF),
        ("PositiveBrush", 0x396F64, 0x396D62),
        ("NegativeBrush", 0x925361, 0x92505F),
        ("CautionBrush", 0x805D39, 0x805D39),
        ("OnFillBrush", 0xF2F5F9, 0xF2F5F9),
        ("DownloadBrush", 0x88ADDA, 0x597FA9),
        ("UploadBrush", 0x7BBBA9, 0x478675),
        ("SeriesPurpleBrush", 0xB6A2D9, 0x886BB1),
        ("SeriesGoldBrush", 0xD7B17A, 0xAA773B),
        ("SeriesRoseBrush", 0xD09BAB, 0xAA617D),
        ("IconSurfaceBrush", 0x293D51, 0x344F69),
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
