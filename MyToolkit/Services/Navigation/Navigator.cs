using MyToolkit.Threading;

namespace MyToolkit.Services.Navigation;

/// <summary>
/// Thin, centralized wrapper around Shell navigation. Every navigation:
///   - runs on the UI thread (callers may be on a background continuation),
///   - is guarded against re-entrancy so a double-tap can't push the same page twice,
///   - never throws to the caller — failures are written to <see cref="AppLogger"/>.
/// This is intentionally a static helper, not a DI service: navigation has no per-call
/// state and a single global re-entrancy guard is exactly what we want.
/// </summary>
public static class Navigator
{
    // 0 = idle, 1 = a navigation is in flight. Interlocked makes the check atomic.
    private static int _navigating;

    // Set while Navigator itself switches route, so that switch is not mistaken for someone else's.
    private static volatile bool _routing;

    /// <summary>A push or pop is running. A tab switch started now would collide with it inside Shell ("Pending Navigations still processing").</summary>
    public static bool IsBusy => Volatile.Read(ref _navigating) != 0 && !_routing;

    private static AppLogger? Logger => ServiceHelper.GetSafe<AppLogger>();

    public static Task PushAsync(Page page) =>
        RunGuarded(nameof(PushAsync), nav => nav.PushAsync(page));

    public static Task PopAsync() =>
        RunGuarded(nameof(PopAsync), nav => nav.PopAsync());

    public static Task PopToRootAsync() =>
        RunGuarded(nameof(PopToRootAsync), nav => nav.PopToRootAsync());

    /// <summary>Presents a page modally — covering the tab bar, with the platform's native
    /// slide-up transition. For screens that stand apart from the tab hierarchy (a full-screen
    /// player, a photo viewer) rather than drilling into it.</summary>
    /// <param name="animated">False when the caller moves the page itself (a drag that opens it).</param>
    public static Task PushModalAsync(Page page, bool animated = true) =>
        RunGuarded(nameof(PushModalAsync), nav => nav.PushModalAsync(page, animated));

    public static Task PopModalAsync(bool animated = true) =>
        RunGuarded(nameof(PopModalAsync), nav => nav.PopModalAsync(animated));

    public static Task GoToAsync(string route) =>
        RunGuarded($"GoToAsync({route})", async _ =>
        {
            _routing = true;
            try
            {
                await MainShell.Current!.GoToAsync(route);
            }
            finally
            {
                _routing = false;
            }
        });

    private static async Task RunGuarded(string op, Func<INavigation, Task> action)
    {
        // Drop overlapping navigations (e.g. rapid double-taps) rather than racing them.
        if (Interlocked.CompareExchange(ref _navigating, 1, 0) != 0)
        {
            Logger?.Log("INFO", $"Navigation '{op}' skipped — another navigation is in progress.");
            return;
        }

        try
        {
            await UiThread.InvokeAsync(async () =>
            {
                var nav = MainShell.Current?.Navigation;
                if (MainShell.Current is null || nav is null)
                {
                    Logger?.Log("INFO", $"Navigation '{op}' skipped — Shell not ready.");
                    return;
                }

                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                await action(nav);
                var took = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                if (took >= 150)
                    Logger?.Log("INFO", $"Navigation '{op}' took {took:0} ms.");
            });
        }
        catch (Exception ex)
        {
            Logger?.LogException(ex, $"Navigation '{op}'");
        }
        finally
        {
            Interlocked.Exchange(ref _navigating, 0);
        }
    }
}
