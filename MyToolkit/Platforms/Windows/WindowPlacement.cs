using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Windows.Graphics;

namespace MyToolkit.Platforms.Windows;

/// <summary>Opens the window at a given size, centered on its display — WinUI's default nearly fills the screen.</summary>
/// <remarks>Native AppWindow in physical pixels: MAUI's Window.X/Y didn't match the display scaling.</remarks>
public static class WindowPlacement
{
    /// <summary>Width and height in device-independent units, capped at 90% of the work area.</summary>
    public static void CenterAtSize(Microsoft.UI.Xaml.Window window, double width, double height)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var scale = GetDpiForWindow(hwnd) / 96.0;
        var area = DisplayArea.GetFromWindowId(window.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;

        var w = (int)Math.Min(width * scale, area.Width * 0.9);
        var h = (int)Math.Min(height * scale, area.Height * 0.9);
        window.AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
