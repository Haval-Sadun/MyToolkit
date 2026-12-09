using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Windows.Graphics;

namespace MyToolkit.Platforms.Windows;

/// <summary>Opens the window where and how big it was last closed (or centered at a default size the first time) and keeps remembering it.</summary>
/// <remarks>Native AppWindow in physical pixels: MAUI's Window.X/Y didn't match the display scaling.</remarks>
public static class WindowPlacement
{
    private const string PreferenceKey = "window.placement";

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

    /// <summary>Restores the saved bounds when they still land on a display, else <see cref="CenterAtSize"/>; saves changes until the window closes.</summary>
    public static void RestoreOrCenter(Microsoft.UI.Xaml.Window window, double width, double height)
    {
        var appWindow = window.AppWindow;
        if (TryLoad(out var rect, out var maximized) && DisplayArea.GetFromRect(rect, DisplayAreaFallback.None) is not null)
        {
            appWindow.MoveAndResize(rect);
            if (maximized && appWindow.Presenter is OverlappedPresenter presenter)
                presenter.Maximize();
        }
        else
            CenterAtSize(window, width, height);

        // Moving fires many events: capture on the UI thread, write once it settles.
        string? pending = null;
        var timer = new Timer(_ => Flush(pending), null, Timeout.Infinite, Timeout.Infinite);
        void OnChanged(AppWindow sender, AppWindowChangedEventArgs args)
        {
            if (!args.DidPositionChange && !args.DidSizeChange)
                return;

            pending = Capture(sender) ?? pending;
            timer.Change(500, Timeout.Infinite);
        }

        appWindow.Changed += OnChanged;
        window.Closed += (_, _) =>
        {
            appWindow.Changed -= OnChanged;
            timer.Dispose();
            Flush(pending);
        };
    }

    private static void Flush(string? value)
    {
        if (value is not null)
            Preferences.Default.Set(PreferenceKey, value);
    }

    private static string? Capture(AppWindow appWindow)
    {
        var state = (appWindow.Presenter as OverlappedPresenter)?.State;
        if (state == OverlappedPresenterState.Minimized)
            return null;

        // A maximized window keeps the restored bounds saved before it.
        if (state == OverlappedPresenterState.Maximized)
            return Preferences.Default.Get(PreferenceKey, "").Split('|')[0] + "|1";

        var p = appWindow.Position;
        var s = appWindow.Size;
        return string.Create(CultureInfo.InvariantCulture, $"{p.X},{p.Y},{s.Width},{s.Height}|0");
    }

    private static bool TryLoad(out RectInt32 rect, out bool maximized)
    {
        rect = default;
        maximized = false;
        var parts = Preferences.Default.Get(PreferenceKey, "").Split('|');
        var n = parts[0].Split(',');
        if (n.Length != 4 || !int.TryParse(n[0], CultureInfo.InvariantCulture, out var x) || !int.TryParse(n[1], CultureInfo.InvariantCulture, out var y) || !int.TryParse(n[2], CultureInfo.InvariantCulture, out var w) || !int.TryParse(n[3], CultureInfo.InvariantCulture, out var h) || w < 300 || h < 300)
            return false;

        rect = new RectInt32(x, y, w, h);
        maximized = parts.Length > 1 && parts[1] == "1";
        return true;
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
