using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.LifecycleEvents;
using MyToolkit.Logging;
using MyToolkit.Services.Navigation;
using MyToolkit.ViewModels;

namespace MyToolkit.Services;

/// <summary>Releases every registered <see cref="IMemoryReleasable"/> once the app is in the background, and refills the visible screen on return. Registered and triggered by UseMyToolkit.</summary>
public sealed class BackgroundMemoryRelease(IEnumerable<IMemoryReleasable> releasables, AppLogger logger) : IDisposable
{
    // A quick switch to another app must not blank the screens; the OS trim signal skips this wait.
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(30);

    private readonly IMemoryReleasable[] _releasables = releasables.ToArray();
    private CancellationTokenSource? _cts;

    public void OnBackgrounded()
    {
        Cancel();
        var cts = _cts = new CancellationTokenSource();
        _ = ReleaseAfterDelayAsync(cts.Token);
    }

    public void OnResumed()
    {
        Cancel();
        MainThread.BeginInvokeOnMainThread(RefillVisible);
    }

    // Still on screen when its lists were dropped: Appearing does not fire again on resume.
    private static void RefillVisible()
    {
        if (MainShell.Current?.CurrentPage?.BindingContext is ILifecycleAware visible)
            visible.OnAppearing();
    }

    /// <summary>The OS says the process is a kill candidate: release now (UI thread).</summary>
    public void ReleaseNow()
    {
        Cancel();
        Release("trim");
    }

    public void Dispose() => Cancel();

    private async Task ReleaseAfterDelayAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(Delay, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        // The continuation may resume off the UI thread; the lists are UI-bound.
        // A resume may have cancelled between the timer and here; releasing after its refill would blank the screen.
        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            if (!token.IsCancellationRequested)
                Release("timer");
        });
    }

    private void Release(string reason)
    {
#if WINDOWS
        Platforms.Windows.WindowsMemoryMonitor.Log(logger, "memory.before_release", ("reason", reason));
#endif
        foreach (var releasable in _releasables)
            releasable.Release();

#if WINDOWS
        Platforms.Windows.WindowsMemoryMonitor.Log(logger, "memory.after_release", ("reason", reason));
#endif
        logger.LogEvent("memory.released_background", ("reason", reason));
    }

    private void Cancel()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

#if ANDROID
    // Started app windows; UI thread only. A new window can start before the old one stops, so one flag is not enough.
    private static int _started;
#endif

    /// <summary>Hooks the platform events MAUI raises Window.Stopped/Resumed from (main window only) and the OS memory signals.</summary>
    internal static void Attach(ILifecycleBuilder events)
    {
#if ANDROID
        // Same sources as MAUI's Window.Stopped and Window.Resumed; OnStop also fires for library activities, which have no window.
        events.AddAndroid(android => android
            .OnStart(activity =>
            {
                if (activity is not MauiAppCompatActivity)
                    return;

                // A new window in a process that stayed alive gets no OnRestart: without this the timer empties the screen in use.
                _started++;
                Current()?.Cancel();
            })
            .OnStop(activity =>
            {
                if (activity is MauiAppCompatActivity && --_started <= 0)
                    Current()?.OnBackgrounded();
            })
            .OnRestart(activity =>
            {
                if (activity is MauiAppCompatActivity)
                    Current()?.OnResumed();
            })
            .OnApplicationTrimMemory((_, level) =>
            {
                // Background and above: process is on the kill list, so free the screens now.
                if (level >= global::Android.Content.TrimMemory.Background)
                    Current()?.ReleaseNow();
            }));
#elif WINDOWS
        // Same sources as MAUI's Window.Stopped (hidden) and Window.Resumed (activated again); a second window does not count.
        events.AddWindows(windows => windows
            .OnVisibilityChanged((window, args) =>
            {
                if (!args.Visible && IsMain(window))
                    Current()?.OnBackgrounded();
            })
            .OnResumed(window =>
            {
                if (IsMain(window))
                    Current()?.OnResumed();
            }));
#elif IOS
        events.AddiOS(ios => ios
            .DidEnterBackground(_ => Current()?.OnBackgrounded())
            .WillEnterForeground(_ => Current()?.OnResumed()));
#endif
    }

#if WINDOWS
    private static bool IsMain(Microsoft.UI.Xaml.Window window) => Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView is Microsoft.UI.Xaml.Window main && ReferenceEquals(main, window);
#endif

    // Resolved per event: no static reference keeps the instance or its releasables alive.
    private static BackgroundMemoryRelease? Current() => ServiceHelper.GetSafe<BackgroundMemoryRelease>();
}
