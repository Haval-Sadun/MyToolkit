using Microsoft.Maui.Platform;
using MyToolkit.Logging;
using MyToolkit.Services;

namespace MyToolkit.Controls;

/// <summary>Where a <see cref="Bubble"/> sits along its anchor.</summary>
public enum BubbleAlignment
{
    /// <summary>Centred on the anchor.</summary>
    Center,

    /// <summary>Left edges level.</summary>
    Start,

    /// <summary>Right edges level (a little past the anchor's edge, so the tail has room).</summary>
    End,
}

/// <summary>Shows any view in a chat-style <see cref="BubbleView"/> above (or, with no room, below) any control: a volume slider over its icon, a hint over a button, a small menu. It is drawn on the window's own root, so nothing dims, nothing is clipped by the page, and a press anywhere else closes it and still reaches what was pressed. One bubble is open at a time.</summary>
/// <remarks>
/// In XAML give the anchor a template and a size, then toggle it from a click:
/// <code>&lt;tk:IconButton tk:Bubble.Width="230" tk:Bubble.Height="48" Clicked="OnClicked"&gt;
///     &lt;tk:Bubble.Template&gt;&lt;DataTemplate&gt;&lt;local:VolumeSlider /&gt;&lt;/DataTemplate&gt;&lt;/tk:Bubble.Template&gt;
/// &lt;/tk:IconButton&gt;</code>
/// then <c>Bubble.Toggle(button)</c>; the bubble's content gets the anchor's binding context. From code use <see cref="Toggle(View, View, double, double, BubbleAlignment, Action)"/> with any view.
/// Close it from <c>Unloaded</c> with <see cref="Hide"/>. On Android the app's activity must derive from <c>ToolkitActivity</c> (it forwards touches). Where a platform has no overlay (iOS here) <c>unavailable</c> runs instead.
/// </remarks>
public static class Bubble
{
    private const double Gap = 4;
    private const double EdgeMargin = 8;
    private const double EndOverhang = 8;

    /// <summary>The widest a bubble that fits its content gets, in dip.</summary>
    public const double MaxAutoWidth = 360;

    /// <summary>Builds the bubble's content when the anchor is toggled; the content gets the anchor's binding context.</summary>
    public static readonly BindableProperty TemplateProperty = BindableProperty.CreateAttached("Template", typeof(DataTemplate), typeof(Bubble), null);

    /// <summary>The bubble's width in dip; zero or less (the default) fits the content, up to <see cref="MaxAutoWidth"/> or the window's width.</summary>
    public static readonly BindableProperty WidthProperty = BindableProperty.CreateAttached("Width", typeof(double), typeof(Bubble), -1d);

    /// <summary>The height in dip of what the bubble shows (the tail comes on top of it); zero or less (the default) fits the content.</summary>
    public static readonly BindableProperty HeightProperty = BindableProperty.CreateAttached("Height", typeof(double), typeof(Bubble), -1d);

    public static readonly BindableProperty AlignmentProperty = BindableProperty.CreateAttached("Alignment", typeof(BubbleAlignment), typeof(Bubble), BubbleAlignment.Center);

    private static View? _owner;
    private static BubbleView? _bubble;
    private static Action? _close;

    public static DataTemplate? GetTemplate(BindableObject view) => (DataTemplate?)view.GetValue(TemplateProperty);

    public static void SetTemplate(BindableObject view, DataTemplate? value) => view.SetValue(TemplateProperty, value);

    public static double GetWidth(BindableObject view) => (double)view.GetValue(WidthProperty);

    public static void SetWidth(BindableObject view, double value) => view.SetValue(WidthProperty, value);

    public static double GetHeight(BindableObject view) => (double)view.GetValue(HeightProperty);

    public static void SetHeight(BindableObject view, double value) => view.SetValue(HeightProperty, value);

    public static BubbleAlignment GetAlignment(BindableObject view) => (BubbleAlignment)view.GetValue(AlignmentProperty);

    public static void SetAlignment(BindableObject view, BubbleAlignment value) => view.SetValue(AlignmentProperty, value);

    /// <summary>True while the bubble is open for <paramref name="anchor"/>.</summary>
    public static bool IsOpenFor(View anchor) => _owner == anchor;

    /// <summary>Opens the bubble built from the anchor's <see cref="TemplateProperty"/>, or closes it when it is already open for this anchor.</summary>
    public static void Toggle(View anchor, Action? unavailable = null)
    {
        if (_owner == anchor)
        {
            Hide(anchor);
            return;
        }

        if (GetTemplate(anchor)?.CreateContent() is not View content)
            return;

        Toggle(anchor, content, GetWidth(anchor), GetHeight(anchor), GetAlignment(anchor), unavailable);
    }

    /// <summary>Opens the bubble over <paramref name="anchor"/> showing <paramref name="content"/>, or closes it when it is already open for this anchor. The content gets the anchor's binding context. A width or height of zero or less fits the content.</summary>
    /// <param name="unavailable">Runs when this platform cannot show the bubble (the volume icon falls back to mute).</param>
    public static void Toggle(View anchor, View content, double width = -1, double height = -1, BubbleAlignment alignment = BubbleAlignment.Center, Action? unavailable = null)
    {
        if (_owner == anchor)
        {
            Hide(anchor);
            return;
        }

        Hide(null);
        var bubble = new BubbleView { Body = content, BindingContext = anchor.BindingContext };
        try
        {
            if (!Attach(anchor, bubble, width, height, alignment))
            {
                Release(bubble);
                unavailable?.Invoke();
                return;
            }

            _owner = anchor;
            _bubble = bubble;
            // An anchor that leaves the screen takes its bubble with it, so no static keeps the page alive.
            anchor.Unloaded += OnAnchorUnloaded;
        }
        catch (Exception ex)
        {
            ServiceHelper.GetSafe<AppLogger>()?.LogErrorEvent("ui.bubble_failed", ex);
            Release(bubble);
        }
    }

    /// <summary>Closes the bubble if it belongs to <paramref name="anchor"/> (null: whoever has it).</summary>
    public static void Hide(View? anchor)
    {
        if (_owner is null || (anchor is not null && _owner != anchor))
            return;

        try
        {
            _close?.Invoke();
        }
        catch (Exception ex)
        {
            ServiceHelper.GetSafe<AppLogger>()?.LogErrorEvent("ui.bubble_close_failed", ex);
        }

        _owner.Unloaded -= OnAnchorUnloaded;

        // The content's bindings keep listening to their source; let go of them with the bubble.
        if (_bubble is not null)
            Release(_bubble);

        _close = null;
        _bubble = null;
        _owner = null;
    }

    private static void OnAnchorUnloaded(object? sender, EventArgs e) => Hide(sender as View);

    private static void Release(BubbleView bubble)
    {
        bubble.BindingContext = null;
        bubble.Body = null;
        bubble.Handler?.DisconnectHandler();
    }

    // The size the bubble takes: the given one, or what the content needs (its width capped, then its height at that width). Needs the native view, so it runs after ToPlatform.
    private static (double Width, double Height) Fit(BubbleView bubble, double width, double height, double windowWidth)
    {
        var fitHeight = height > 0 ? height + BubbleView.TailHeight : -1;
        if (width > 0 && fitHeight > 0)
        {
            bubble.WidthRequest = width;
            bubble.HeightRequest = fitHeight;
            return (width, fitHeight);
        }

        var maxWidth = Math.Min(MaxAutoWidth, Math.Max(1, windowWidth - 2 * EdgeMargin));
        var size = bubble.Measure(width > 0 ? width : maxWidth, fitHeight > 0 ? fitHeight : double.PositiveInfinity);
        var fittedWidth = width > 0 ? width : Math.Min(Math.Ceiling(size.Width), maxWidth);
        var fittedHeight = fitHeight > 0 ? fitHeight : Math.Ceiling(size.Height);
        bubble.WidthRequest = fittedWidth;
        bubble.HeightRequest = fittedHeight;
        return (fittedWidth, fittedHeight);
    }

    // Above the anchor with the tail pointing at it; below it (no tail) when there is no room above.
    private static (double Left, double Top, bool Above) Place(double anchorLeft, double anchorTop, double anchorWidth, double anchorHeight, double windowWidth, double width, double height, BubbleAlignment alignment)
    {
        var left = alignment switch
        {
            BubbleAlignment.Start => anchorLeft,
            BubbleAlignment.End => anchorLeft + anchorWidth + EndOverhang - width,
            _ => anchorLeft + anchorWidth / 2 - width / 2,
        };

        left = Math.Clamp(left, EdgeMargin, Math.Max(EdgeMargin, windowWidth - width - EdgeMargin));
        var top = anchorTop - height - Gap;
        return top >= EdgeMargin ? (left, top, true) : (left, anchorTop + anchorHeight + Gap, false);
    }

#if ANDROID
    private static global::Android.Views.View? _native;
    private static global::Android.Views.View? _anchorNative;

    private static bool Attach(View anchor, BubbleView bubble, double width, double height, BubbleAlignment alignment)
    {
        if (Platform.CurrentActivity is not { } activity || anchor.Handler?.PlatformView is not global::Android.Views.View anchorNative || Application.Current?.Windows.FirstOrDefault()?.Handler?.MauiContext is not { } context)
            return false;

        // The root of the window the anchor is in: a modal page may live in a window of its own, above the activity's.
        var content = anchorNative.RootView as global::Android.Views.ViewGroup ?? activity.Window?.DecorView as global::Android.Views.ViewGroup;
        if (content is null)
            return false;

        var density = content.Resources?.DisplayMetrics?.Density ?? 1f;
        var anchorAt = new int[2];
        var contentAt = new int[2];
        anchorNative.GetLocationInWindow(anchorAt);
        content.GetLocationInWindow(contentAt);
        var anchorLeft = (anchorAt[0] - contentAt[0]) / density;
        var anchorTop = (anchorAt[1] - contentAt[1]) / density;
        var anchorWidth = anchorNative.Width / density;
        var native = bubble.ToPlatform(context);
        (width, height) = Fit(bubble, width, height, content.Width / density);
        var placed = Place(anchorLeft, anchorTop, anchorWidth, anchorNative.Height / density, content.Width / density, width, height, alignment);

        bubble.PointTailAt(anchorLeft + anchorWidth / 2 - placed.Left, width);
        if (!placed.Above)
            bubble.HideTail();

        var layout = new global::Android.Widget.FrameLayout.LayoutParams((int)(width * density), (int)(height * density), global::Android.Views.GravityFlags.Top | global::Android.Views.GravityFlags.Left)
        {
            LeftMargin = (int)(placed.Left * density),
            TopMargin = (int)(placed.Top * density),
        };
        content.AddView(native, layout);
        // Above the rest of its window (a modal page can be drawn higher than its siblings).
        native.Elevation = 32 * density;
        native.BringToFront();
        _native = native;
        _anchorNative = anchorNative;
        _close = () =>
        {
            content.RemoveView(native);
            _native = null;
            _anchorNative = null;
        };
        return true;
    }

    /// <summary>Called by <c>ToolkitActivity</c> for every touch the activity gets: a press outside the bubble and its anchor closes it. The touch is not consumed, so it still reaches whatever was pressed.</summary>
    internal static void OnTouch(global::Android.Views.MotionEvent e)
    {
        if (_native is null || e.ActionMasked != global::Android.Views.MotionEventActions.Down)
            return;

        if (!Contains(_native, e.RawX, e.RawY) && !Contains(_anchorNative, e.RawX, e.RawY))
            Hide(null);
    }

    private static bool Contains(global::Android.Views.View? view, float x, float y)
    {
        if (view is null)
            return false;

        var at = new int[2];
        view.GetLocationOnScreen(at);
        return x >= at[0] && x <= at[0] + view.Width && y >= at[1] && y <= at[1] + view.Height;
    }
#elif WINDOWS
    private static bool Attach(View anchor, BubbleView bubble, double width, double height, BubbleAlignment alignment)
    {
        // The anchor's own window: a floating player can be a second window.
        var window = anchor.Window ?? Application.Current?.Windows.FirstOrDefault();
        if ((window?.Handler?.PlatformView as global::Microsoft.UI.Xaml.Window)?.Content is not global::Microsoft.UI.Xaml.Controls.Panel root || window.Handler.MauiContext is not { } context || anchor.Handler?.PlatformView is not global::Microsoft.UI.Xaml.FrameworkElement anchorNative)
            return false;

        if (bubble.ToPlatform(context) is not global::Microsoft.UI.Xaml.FrameworkElement native)
            return false;

        var at = anchorNative.TransformToVisual(root).TransformPoint(new global::Windows.Foundation.Point(0, 0));
        (width, height) = Fit(bubble, width, height, root.ActualWidth);
        var placed = Place(at.X, at.Y, anchorNative.ActualWidth, anchorNative.ActualHeight, root.ActualWidth, width, height, alignment);
        bubble.PointTailAt(at.X + anchorNative.ActualWidth / 2 - placed.Left, width);
        if (!placed.Above)
            bubble.HideTail();

        native.HorizontalAlignment = global::Microsoft.UI.Xaml.HorizontalAlignment.Left;
        native.VerticalAlignment = global::Microsoft.UI.Xaml.VerticalAlignment.Top;
        native.Margin = new global::Microsoft.UI.Xaml.Thickness(placed.Left, placed.Top, 0, 0);
        root.Children.Add(native);

        // handledEventsToo: the pressed control may mark the press handled; the bubble still closes.
        void OnPressed(object sender, global::Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            var pressed = e.GetCurrentPoint(root).Position;
            if (!Contains(root, native, pressed) && !Contains(root, anchorNative, pressed))
                Hide(null);
        }

        var handler = new global::Microsoft.UI.Xaml.Input.PointerEventHandler(OnPressed);
        root.AddHandler(global::Microsoft.UI.Xaml.UIElement.PointerPressedEvent, handler, true);
        _close = () =>
        {
            root.RemoveHandler(global::Microsoft.UI.Xaml.UIElement.PointerPressedEvent, handler);
            root.Children.Remove(native);
        };
        return true;
    }

    private static bool Contains(global::Microsoft.UI.Xaml.UIElement root, global::Microsoft.UI.Xaml.FrameworkElement element, global::Windows.Foundation.Point at)
    {
        var origin = element.TransformToVisual(root).TransformPoint(new global::Windows.Foundation.Point(0, 0));
        return at.X >= origin.X && at.X <= origin.X + element.ActualWidth && at.Y >= origin.Y && at.Y <= origin.Y + element.ActualHeight;
    }
#else
    private static bool Attach(View anchor, BubbleView bubble, double width, double height, BubbleAlignment alignment) => false;
#endif
}
