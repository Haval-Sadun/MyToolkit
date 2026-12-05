using Microsoft.Maui.LifecycleEvents;
using MyToolkit.Services.Popups;

namespace MyToolkit.Hosting;

/// <summary>The second startup stage: the app's resources only exist once its Application and first window do, so the resource checks and the popup theme run on the first platform event after that.</summary>
internal static class ToolkitStartup
{
    private static int _ready;

    internal static void Attach(ILifecycleBuilder events, MyToolkitOptions options)
    {
#if ANDROID
        // Library activities (file picker callbacks) can be created first after a process restart; only a MAUI activity is the app's.
        events.AddAndroid(android => android.OnCreate((activity, _) =>
        {
            if (activity is Microsoft.Maui.MauiAppCompatActivity)
                OnAppReady(options, activity);
        }));
#elif WINDOWS
        events.AddWindows(windows => windows.OnWindowCreated(_ => OnAppReady(options, null)));
#elif IOS
        // A scene-based app may never get the app-level OnActivated, so whichever of these comes first runs the checks (once Application exists).
        events.AddiOS(ios => ios.FinishedLaunching((_, _) => OnAppReadyIfCreated(options)).OnActivated(_ => OnAppReadyIfCreated(options)).SceneWillConnect((_, _, _) => OnAppReadyIfCreated(options)));
#endif
    }

#if IOS
    private static bool OnAppReadyIfCreated(MyToolkitOptions options)
    {
        if (Application.Current is null)
            return true;

        OnAppReady(options, null);
        return true;
    }
#endif

    private static void OnAppReady(MyToolkitOptions options, object? activity)
    {
        if (Interlocked.Exchange(ref _ready, 1) != 0)
            return;

        var problems = new List<string>();
        if (Application.Current is not { } app)
        {
            problems.Add("Application.Current is not set when the first window is created.");
            ToolkitChecks.ThrowIfAny(problems);
            return;
        }

        bool HasColor(string key) => app.Resources.TryGetValue(key, out var value) && value is Color;
        bool HasStyle(string key) => app.Resources.TryGetValue(key, out var value) && value is Style;

        ToolkitChecks.ColorTokens(problems, HasColor, options.ColorTokens);
        ToolkitChecks.Styles(problems, HasStyle, ToolkitChecks.RequiredStyles);
        ToolkitChecks.Palette(problems, options.Popups!, HasColor);
#if ANDROID
        if (activity is not Platforms.Android.ToolkitActivity)
            problems.Add("MainActivity must derive from MyToolkit.Platforms.Android.ToolkitActivity: SegmentedControl swipes and the tab-bar inset need its hooks.");
#endif
        options.Validate?.Invoke(problems);
        ToolkitChecks.ThrowIfAny(problems);

        PopupTheme.Initialize(app, options.Popups);
    }
}
