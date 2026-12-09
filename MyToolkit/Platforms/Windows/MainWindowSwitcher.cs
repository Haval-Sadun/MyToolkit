using Microsoft.UI.Windowing;
using MyToolkit.Logging;
using MyToolkit.Services;

namespace MyToolkit.Platforms.Windows;

/// <summary>Keeps the main window and at most one window that replaces it (a floating player, say): opening the replacement hides the main window, closing it brings the main window back. Registered by UseMyToolkit; the app attaches its main window when it is created.</summary>
public sealed class MainWindowSwitcher(AppLogger logger)
{
    private Microsoft.UI.Xaml.Window? _main;
    private Window? _replacement;

    /// <summary>True once the app is exiting: the main window's close button must really close.</summary>
    public bool IsQuitting { get; private set; }

    public bool HasReplacement => _replacement is not null;

    /// <summary>The platform window of the main window, registered when it is created.</summary>
    public void AttachMain(Microsoft.UI.Xaml.Window window) => _main = window;

    public void DetachMain() => _main = null;

    /// <summary>The notification-area icon, when the app asked for one.</summary>
    internal WindowsTrayIcon? Tray { get; set; }

    /// <summary>What the tray icon's tooltip says; nothing happens without a tray icon.</summary>
    public void SetTrayTip(string text) => Tray?.SetTip(text);

    /// <summary>Opens <paramref name="page"/> in a new window (set up by <paramref name="configure"/>) and hides the main window. Throws when the window cannot be opened.</summary>
    public void OpenReplacement(Page page, Action<Window> configure)
    {
        var window = new GuardedWindow(page);
        configure(window);
        var app = Application.Current ?? throw new InvalidOperationException("No Application to open the window in.");
        window.Destroying += OnReplacementDestroying;
        _replacement = window;
        try
        {
            app.OpenWindow(window);
            _main?.AppWindow.Hide();
        }
        catch
        {
            window.Destroying -= OnReplacementDestroying;
            _replacement = null;
            throw;
        }
    }

    public void CloseReplacement()
    {
        if (_replacement is { } open)
            Application.Current?.CloseWindow(open);
    }

    /// <summary>Brings the main window to the front; the replacement closes first when it is open.</summary>
    public void ShowMain()
    {
        // The closing replacement brings the main window back itself.
        if (_replacement is not null)
        {
            CloseReplacement();
            return;
        }

        RestoreMain();
    }

    public void Quit()
    {
        IsQuitting = true;
        Application.Current?.Quit();
    }

    private void OnReplacementDestroying(object? sender, EventArgs e)
    {
        _replacement = null;
        if (sender is not Window window)
            return;

        window.Destroying -= OnReplacementDestroying;

        // MAUI keeps resizing the custom title bar on layout updates and throws once the native window is gone.
        window.TitleBar = null;
        if (IsQuitting)
            return;

        // Not inside the closing window's own event: MAUI is still tracking that window's deactivation and throws.
        Application.Current?.Dispatcher.Dispatch(RestoreMain);
    }

    private void RestoreMain()
    {
        if (_main is not { } main)
            return;

        try
        {
            main.AppWindow.Show();
            (main.AppWindow.Presenter as OverlappedPresenter)?.Restore();
            main.Activate();
        }
        catch (Exception ex)
        {
            logger.LogErrorEvent("window.restore_main_failed", ex);
        }
    }
}
