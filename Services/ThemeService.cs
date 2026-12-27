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
        ("PageBrush", 0x0D1422, 0xF3F6FB),
        ("PanelBrush", 0x161F30, 0xFFFFFF),
        ("RaisedBrush", 0x233047, 0xEAF0F8),
        ("AlternateBrush", 0x1A2639, 0xF7F9FD),
        ("SelectedBrush", 0x203D60, 0xDDEBFF),
        ("LineBrush", 0x29394F, 0xDCE4EF),
        ("EdgeBrush", 0x3B4C65, 0xC4D0DF),
        ("StrongEdgeBrush", 0x52657D, 0x97A9BF),
        ("TextBrush", 0xF2F6FF, 0x14233B),
        ("BodyBrush", 0xD3DEEF, 0x344861),
        ("MutedBrush", 0xA6B7D0, 0x53657D),
        ("DisabledBrush", 0x90A2BA, 0x63758D),
        ("AccentBrush", 0x2563D9, 0x1857C8),
        ("FocusBrush", 0x478CFF, 0x2466DA),
        ("LinkBrush", 0x82BEFF, 0x1555B5),
        ("SuccessBrush", 0x55DFB3, 0x047455),
        ("WarningBrush", 0xFFD075, 0x905407),
        ("DangerBrush", 0xFF969D, 0xB51D37),
        ("VioletBrush", 0xCBA7FF, 0x7537B7),
        ("ErrorSurfaceBrush", 0x4B202A, 0xFFE4E7),
        ("WarningSurfaceBrush", 0x493314, 0xFFF1D2),
        ("PositiveBrush", 0x087858, 0x067355),
        ("NegativeBrush", 0xB52E42, 0xB32237),
        ("CautionBrush", 0x975206, 0x924C06),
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
