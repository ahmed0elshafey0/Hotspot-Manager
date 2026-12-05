using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace HotspotManager.Services;

/// <summary>Applies Windows 11 native title-bar colors without replacing WPF window chrome.</summary>
public static class WindowTitleBarTheme
{
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_TEXT_COLOR = 36;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    public static void Apply(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;

            // DWM color values use COLORREF byte order: 0x00BBGGRR.
            Set(hwnd, DWMWA_CAPTION_COLOR, ColorRef(0x1F, 0x1F, 0x23));
            Set(hwnd, DWMWA_BORDER_COLOR, ColorRef(0x37, 0x41, 0x51));
            Set(hwnd, DWMWA_TEXT_COLOR, ColorRef(0xF9, 0xFA, 0xFB));
        }
        catch
        {
            // Keep the native window usable on unsupported Windows versions or theme configurations.
        }
    }

    private static int ColorRef(byte red, byte green, byte blue) => red | (green << 8) | (blue << 16);

    private static void Set(IntPtr hwnd, int attribute, int color)
    {
        _ = DwmSetWindowAttribute(hwnd, attribute, ref color, sizeof(int));
    }
}
