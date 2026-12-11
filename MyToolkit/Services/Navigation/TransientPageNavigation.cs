using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Platform;
using MyToolkit.Logging;

namespace MyToolkit.Services.Navigation;

/// <summary>Builds, pushes and disposes transient drill-down (detail) pages.</summary>
/// <remarks>Sole owner of these pages' view-model disposal, so pages leave ToolkitPage.DisposeViewModelOnPop off.</remarks>
public static class TransientPageNavigation
{
    // UI-thread only: pushes and Shell.Navigated both run there.
    private static readonly HashSet<Page> Pushed = [];

    // A long artist-to-artist chain made every push and sheet slower until touches died; the oldest middle pages go first.
    private const int MaxDepth = 3;

    /// <summary>Builds the page and its view-model outside the container: the root provider keeps every IDisposable transient it resolves alive until app exit.</summary>
    public static TPage Create<TPage, TViewModel>(IServiceProvider services) where TPage : Page where TViewModel : class
    {
        var viewModel = ActivatorUtilities.CreateInstance<TViewModel>(services);
        return ActivatorUtilities.CreateInstance<TPage>(services, viewModel);
    }

    /// <summary>Pushes <paramref name="page"/>; a push dropped by Navigator (e.g. a double-tap) is disposed straight away.</summary>
    public static async Task PushAsync(Page page)
    {
        if (await TryReturnToAsync(page))
        {
            Dispose(page);
            return;
        }

        TrimStack();
        await Navigator.PushAsync(page);

        if (MainShell.Current?.Navigation.NavigationStack.Contains(page) == true)
        {
            Pushed.Add(page);
            page.NavigatedFrom += OnNavigatedFrom;
        }
        else
        {
            Dispose(page);
        }
    }

    // The same page already in the stack: drop the pages above it and show it, instead of stacking a copy.
    private static async Task<bool> TryReturnToAsync(Page page)
    {
        if (page.BindingContext is not IDetailKey { DetailKey: { } key } || MainShell.Current?.Navigation is not { } navigation)
            return false;

        var stack = navigation.NavigationStack;
        var index = -1;
        for (var i = stack.Count - 1; i > 0; i--)
        {
            if (stack[i] is { } candidate && candidate.GetType() == page.GetType() && candidate.BindingContext is IDetailKey { DetailKey: { } other } && other == key)
            {
                index = i;
                break;
            }
        }

        if (index < 0)
            return false;

        for (var i = stack.Count - 2; i > index; i--)
        {
            var middle = stack[i];
            try
            {
                navigation.RemovePage(middle);
            }
            catch (Exception ex)
            {
                ServiceHelper.GetSafe<AppLogger>()?.LogEvent("nav.trim_failed", ("error", ex.GetType().Name));
                return false;
            }

            Release(middle);
        }

        if (index < stack.Count - 1)
            await Navigator.PopAsync();

        return true;
    }

    private static void TrimStack()
    {
        if (MainShell.Current?.Navigation is not { } navigation)
            return;

        while (navigation.NavigationStack.Count > MaxDepth + 1 && navigation.NavigationStack[1] is { } oldest)
        {
            try
            {
                navigation.RemovePage(oldest);
            }
            catch (Exception ex)
            {
                // Shell refused: keep the page and the deeper stack rather than crash.
                ServiceHelper.GetSafe<AppLogger>()?.LogEvent("nav.trim_failed", ("error", ex.GetType().Name));
                return;
            }

            Release(oldest);
        }
    }

    // A plain pop (or Android's back button) releases the page at once; Shell.OnNavigated stays as the net for pop-to-root and for any page this misses.
    private static void OnNavigatedFrom(object? sender, NavigatedFromEventArgs e)
    {
        if (sender is not Page page || !Pushed.Contains(page))
            return;

        // Still on the stack: another page was pushed on top of it.
        if (MainShell.Current?.Navigation.NavigationStack.Contains(page) == true)
            return;

        Pushed.Remove(page);
        Dispose(page);
    }

    /// <summary>Call from Shell.OnNavigated: disposes every pushed page no longer on any tab's stack — pop-to-root never raises the middle pages' OnNavigatedFrom.</summary>
    public static void ReleasePopped(Shell shell)
    {
        if (Pushed.Count == 0)
            return;

        var live = shell.Items.SelectMany(item => item.Items).SelectMany(section => section.Stack).ToHashSet();
        foreach (var page in Pushed.Where(page => !live.Contains(page)).ToList())
        {
            Pushed.Remove(page);
            Dispose(page);
        }
    }

    // A page removed from under the stack never gets its native views torn down by Shell: disconnect them now so their Java references go at the next collection.
    private static void Release(Page page)
    {
        if (Pushed.Remove(page))
            Dispose(page);

        try
        {
            page.DisconnectHandlers();
        }
        catch (Exception ex)
        {
            ServiceHelper.GetSafe<AppLogger>()?.LogEvent("nav.disconnect_failed", ("error", ex.GetType().Name));
        }
    }

    private static void Dispose(Page page)
    {
        page.NavigatedFrom -= OnNavigatedFrom;
        (page.BindingContext as IDisposable)?.Dispose();
    }
}
