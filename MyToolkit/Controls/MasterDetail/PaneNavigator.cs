using MyToolkit.Logging;

namespace MyToolkit.Controls;

/// <summary>Base for a page navigator whose items open in the page detail pane when it is wide: opens an item (or any screen) there, marking it in the page selection, and tells the caller when no pane is active so it can push a page instead.</summary>
public abstract class PaneNavigator<TKey>(InlinePanes panes, PaneSelection<TKey> selection) where TKey : struct, IEquatable<TKey>
{
    /// <summary>For a derived navigator whose fallback pushes a page the same way.</summary>
    protected InlinePanes Panes => panes;

    /// <summary>Opens, from the master list, the page content in the active pane: it replaces whatever the pane shows (back to the root, then one screen), marked by <paramref name="key"/> (none for no mark) until it closes. The same item tapped again while it is the only screen open does nothing.</summary>
    protected bool TryOpen<TPage, TViewModel>(TKey? key, string title, Action<TPage>? initialize) where TPage : ContentPage where TViewModel : class
    {
        if (!panes.TryGetActive(out var pane))
            return false;

        if (key is { } open && pane.Depth == 2 && selection.IsSelected(open))
            return true;

        Show(pane, key, panes.FromPage<TPage, TViewModel>(title, initialize, selection.Clear));
        return true;
    }

    /// <summary>Opens, from the master list, a screen built by the caller (a grid, a list) in the active pane; it replaces whatever the pane shows.</summary>
    protected bool TryShow(TKey? key, Func<DetailPane> screen)
    {
        if (!panes.TryGetActive(out var pane))
            return false;

        Show(pane, key, screen());
        return true;
    }

    // One replace step: the old screens go and the new one is in, with the root never rendered in between.
    private void Show(MasterDetailView pane, TKey? key, DetailPane screen)
    {
        CrashTrail.Default.Mark("pane", $"open key={key} depth={pane.Depth}");
        panes.Replace(pane, screen);

        // Set after the old screens closed (each clears the mark as it goes).
        if (key is { } mark)
            selection.Set(mark);
        else
            selection.Clear();
    }
}
