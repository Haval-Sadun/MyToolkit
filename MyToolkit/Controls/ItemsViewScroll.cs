#if WINDOWS
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MauiItemsView = Microsoft.Maui.Controls.ItemsView;
using VisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;
#else
using MauiItemsView = Microsoft.Maui.Controls.ItemsView;
#endif

namespace MyToolkit.Controls;

/// <summary>Scrolls an ungrouped list to an item without the Windows hang: WinUI's <c>ItemsView.StartBringItemIntoView</c>, which <c>ScrollTo</c> calls, never returns when the row is recycled while it is laid out.</summary>
/// <remarks>Same steps as dotnet/maui#42072; go back to <c>ScrollTo</c> once the MAUI version in use has that fix.</remarks>
public static class ItemsViewScroll
{
    public static void ScrollToIndex(this MauiItemsView view, int index, ScrollToPosition position, bool animate)
    {
#if WINDOWS
        if (view.Handler?.PlatformView is not FrameworkElement { IsLoaded: true } native || FindRepeater(native) is not { } repeater || !Has(repeater, index))
            return;

        var element = repeater.GetOrCreateElement(index);
        element.UpdateLayout();

        // The layout can change the list or recycle the row.
        if (!Has(repeater, index))
            return;

        if (repeater.GetElementIndex(element) != index)
        {
            element = repeater.GetOrCreateElement(index);
            if (repeater.GetElementIndex(element) != index)
                return;

            animate = false;
        }

        var ratio = position switch { ScrollToPosition.Start => 0d, ScrollToPosition.Center => 0.5, ScrollToPosition.End => 1d, _ => double.NaN };
        element.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = animate, VerticalAlignmentRatio = ratio, HorizontalAlignmentRatio = ratio });
#else
        view.ScrollTo(index, position: position, animate: animate);
#endif
    }

#if WINDOWS
    private static bool Has(ItemsRepeater repeater, int index) => index >= 0 && index < (repeater.ItemsSourceView?.Count ?? 0);

    private static ItemsRepeater? FindRepeater(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as ItemsRepeater ?? FindRepeater(child)) is { } found)
                return found;
        }

        return null;
    }
#endif
}
