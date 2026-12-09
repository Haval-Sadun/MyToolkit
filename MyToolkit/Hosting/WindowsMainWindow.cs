#if WINDOWS
using Microsoft.Maui.LifecycleEvents;
using Microsoft.UI.Windowing;
using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Platforms.Windows;

namespace MyToolkit.Hosting;

/// <summary>What every Windows app wants from its first window: it opens where it was closed, a tray icon and hide-on-close if the app asked for them, and the switcher knows it.</summary>
internal static class WindowsMainWindow
{
    internal static void Attach(ILifecycleBuilder events, ToolkitWindowsOptions options)
    {
        // Process-lifetime subscription: OnLaunching fires once.
        events.AddWindows(windows => windows.OnLaunching((app, _) => app.UnhandledException += WinUIUnhandled.Handle));

        // The hook runs for every window, a floating one included: only the first is the main window.
        var created = false;
        events.AddWindows(windows => windows.OnWindowCreated(window =>
        {
            if (created)
                return;

            created = true;
            AttachMain(window, options);
        }));
    }

    private static void AttachMain(Microsoft.UI.Xaml.Window window, ToolkitWindowsOptions options)
    {
        WindowPlacement.RestoreOrCenter(window, options.DefaultSize.Width, options.DefaultSize.Height);
        if (IPlatformApplication.Current?.Services is not { } services)
            return;

        var switcher = services.GetRequiredService<MainWindowSwitcher>();
        switcher.AttachMain(window);

        var appWindow = window.AppWindow;
        Action? detach = null;
        if (options.Tray is { } tray)
            detach = AttachTray(window, appWindow, switcher, tray, services.GetRequiredService<AppLogger>());

        options.OnMainWindowCreated?.Invoke(window);
        window.Closed += (_, _) =>
        {
            detach?.Invoke();
            switcher.DetachMain();
        };
    }

    private static Action AttachTray(Microsoft.UI.Xaml.Window window, AppWindow appWindow, MainWindowSwitcher switcher, TrayOptions options, AppLogger logger)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var icon = new WindowsTrayIcon(hwnd, options.Tip, options.Menu(), () => (options.OnClick ?? switcher.ShowMain)(), switcher.ShowMain, id =>
        {
            switch (id)
            {
                case ToolkitWindowsOptions.ShowCommand:
                    switcher.ShowMain();
                    break;
                case ToolkitWindowsOptions.QuitCommand:
                    switcher.Quit();
                    break;
                default:
                    options.OnCommand?.Invoke(id);
                    break;
            }
        }, logger);
        switcher.Tray = icon;

        void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
        {
            if (switcher.IsQuitting || !options.HideOnClose())
                return;

            args.Cancel = true;
            sender.Hide();
        }

        appWindow.Closing += OnClosing;
        return () =>
        {
            appWindow.Closing -= OnClosing;
            switcher.Tray = null;
            icon.Dispose();
        };
    }
}
#endif
