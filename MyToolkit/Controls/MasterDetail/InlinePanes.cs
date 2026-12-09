using MyToolkit.Collections;
using MyToolkit.Logging;
using MyToolkit.Services.Navigation;
using MyToolkit.ViewModels;

namespace MyToolkit.Controls;

/// <summary>Registry of the master-detail panes on screen. While a page's pane is wide and its page is the current Shell page (nothing pushed or modal over it), a drill-down opens in that pane's own stack; otherwise a page is pushed as usual.</summary>
/// <remarks>Held weakly: this service outlives the pages. Each screen the pane drops has its view-model disposed by the pane. Registered by <c>UseMyToolkit</c>.</remarks>
public sealed class InlinePanes(IServiceProvider services)
{
    /// <summary>Set on any element of a page that the host page already provides (a player bar, a footer): it is hidden when the page is shown inline in a pane.</summary>
    public static readonly BindableProperty HideWhenInlinedProperty = BindableProperty.CreateAttached("HideWhenInlined", typeof(bool), typeof(InlinePanes), false);

    private readonly WeakList<MasterDetailView> _panes = new();
    private readonly WeakList<PaneScope> _scopes = new();

    public static bool GetHideWhenInlined(VisualElement view) => (bool)view.GetValue(HideWhenInlinedProperty);

    public static void SetHideWhenInlined(VisualElement view, bool value) => view.SetValue(HideWhenInlinedProperty, value);

    /// <summary>A page calls this when its pane reaches the screen and <see cref="Detach"/> when it leaves.</summary>
    public void Attach(MasterDetailView pane) => _panes.Add(pane);

    public void Detach(MasterDetailView pane) => _panes.Remove(pane);

    /// <summary>Pushes a screen on the pane. The screen under it is told it disappeared (it drops its subscriptions); the pane tells it again when it is back on top.</summary>
    public void Push(MasterDetailView pane, DetailPane screen)
    {
        _scopes.RemoveWhere(scope => scope.IsDisposed);
        foreach (var scope in _scopes.Alive())
        {
            if (scope.Owner == pane)
                scope.OnDisappearing();
        }

        if (screen.ViewModel is PaneScope pushed)
        {
            pushed.Owner = pane;
            _scopes.Add(pushed);
        }

        CrashTrail.Default.Mark("pane", $"push \"{screen.Title}\" depth={pane.Depth} before");
        var started = Perf.Start();
        pane.Push(screen);
        Perf.Stop("pane_push", started);
        CrashTrail.Default.Mark("pane", $"push done depth={pane.Depth} after");
    }

    /// <summary>Replaces every screen above the root with <paramref name="screen"/> in one step: the root is never rendered in between (rebuilding it only to cover it again was slow, and tearing that big subtree down at once crashed the Windows renderer). With only the root on the pane it is a push.</summary>
    public void Replace(MasterDetailView pane, DetailPane screen)
    {
        _scopes.RemoveWhere(scope => scope.IsDisposed);
        foreach (var scope in _scopes.Alive())
        {
            if (scope.Owner == pane)
                scope.OnDisappearing();
        }

        if (screen.ViewModel is PaneScope pushed)
        {
            pushed.Owner = pane;
            _scopes.Add(pushed);
        }

        CrashTrail.Default.Mark("pane", $"replace \"{screen.Title}\" depth={pane.Depth} before");
        var started = Perf.Start();
        pane.ReplaceAboveRoot(screen);
        Perf.Stop("pane_replace", started);
        CrashTrail.Default.Mark("pane", $"replace done depth={pane.Depth} after");
    }

    /// <summary>The page left the screen (another tab): the open screens stop following their data.</summary>
    public void Suspend(MasterDetailView pane)
    {
        foreach (var scope in _scopes.Alive())
        {
            if (scope.Owner == pane)
                scope.OnDisappearing();
        }
    }

    /// <summary>The page is back: the screen on top follows its data again.</summary>
    public void Resume(MasterDetailView pane) => _scopes.Alive().LastOrDefault(scope => scope.Owner == pane && !scope.IsDisposed)?.OnAppearing();

    /// <summary>The wide pane whose page is the one on screen, if any.</summary>
    public bool TryGetActive(out MasterDetailView pane)
    {
        pane = null!;
        var shell = MainShell.Current;
        if (shell is null || shell.Navigation.ModalStack.Count > 0)
            return false;

        foreach (var candidate in _panes.Alive())
        {
            if (!candidate.IsWide)
                continue;

            // A hidden pane (the other half of a tabbed page) is not the one in use.
            var visible = true;
            for (Element? element = candidate; element is not null; element = element.Parent)
            {
                if (element is VisualElement { IsVisible: false })
                    visible = false;

                if (element != shell.CurrentPage)
                    continue;

                if (!visible)
                    break;

                pane = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>Pushes a drill-down on top of whatever the active pane shows. False when no pane is active: the caller pushes a page.</summary>
    public bool TryPush<TPage, TViewModel>(string title, Action<TPage>? initialize) where TPage : ContentPage where TViewModel : class
    {
        if (!TryGetActive(out var pane))
            return false;

        Push(pane, FromPage<TPage, TViewModel>(title, initialize, null));
        return true;
    }

    /// <summary>The one call a navigator makes: in the active pane when there is one, else a transient page pushed over the app.</summary>
    public async Task OpenAsync<TPage, TViewModel>(string title, Action<TPage>? initialize) where TPage : ContentPage where TViewModel : class
    {
        if (TryPush<TPage, TViewModel>(title, initialize))
            return;

        var started = Perf.Start();
        var page = TransientPageNavigation.Create<TPage, TViewModel>(services);
        initialize?.Invoke(page);
        Perf.Stop("page_build", started, typeof(TPage).Name);
        await TransientPageNavigation.PushAsync(page);
        Perf.Stop("nav_push", started, typeof(TPage).Name);
    }

    /// <summary>Takes the page content and view-model; the page itself is dropped, and its back bar and every <see cref="HideWhenInlinedProperty"/> element (the host page has its own) are hidden.</summary>
    public DetailPane FromPage<TPage, TViewModel>(string title, Action<TPage>? initialize, Action? closed) where TPage : ContentPage where TViewModel : class
    {
        var started = Perf.Start();
        var page = TransientPageNavigation.Create<TPage, TViewModel>(services);
        initialize?.Invoke(page);
        Perf.Stop("page_build", started, typeof(TPage).Name);

        var content = page.Content!;
        page.Content = null;
        content.BindingContext = page.BindingContext;
        if (page is IInlineHostable hostable)
            hostable.OnHostedInline();

        // A header that shows the title itself makes the pane bar's copy redundant: only the back arrow stays.
        var titled = HideChrome(content);
        return new DetailPane(titled ? string.Empty : title, content, new PaneScope(page.BindingContext as ToolkitViewModel, closed), false);
    }

    /// <summary>The pane root screen: a fresh view from <paramref name="template"/> every time it is shown, with a not-busy view-model so the busy scrim follows the root.</summary>
    public static DetailPane Root(string title, DataTemplate template, object? bindingContext) => new(title, new PaneRoot { Template = template, BindingContext = bindingContext }, new PaneScope(null, null));

    private static bool Inline(View view)
    {
        if (view is not DetailHeader header)
            return HideChrome(view);

        header.IsInline = true;
        return true;
    }

    // Reads the flag off each element: no registry, so nothing is kept alive past its page. True when a DetailHeader was switched to its inline look.
    private static bool HideChrome(IVisualTreeElement element)
    {
        var titled = false;
        foreach (var child in element.GetVisualChildren())
        {
            if (child is DetailTopBar || (child is VisualElement visual && GetHideWhenInlined(visual)))
            {
                ((VisualElement)child).IsVisible = false;
                continue;
            }

            titled |= child switch
            {
                DetailHeader header => Inline(header),
                StructuredItemsView { Header: View listHeader } => Inline(listHeader),
                _ => false,
            };

            titled |= HideChrome(child);
        }

        return titled;
    }
}
