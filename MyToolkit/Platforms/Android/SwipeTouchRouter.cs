using Android.App;
using Android.Views;
using MyToolkit.Controls;
using MyToolkit.Gestures;

namespace MyToolkit.Platforms.Android;

/// <summary>Routes a sideways drag over a control's zone (a <see cref="SegmentedControl"/>'s content, a <see cref="DragArea"/>'s routed zone) to that control, before any view sees it.
/// A MAUI pan recognizer on a parent never hears a drag that a scrolling list (RecyclerView) child already took; the activity sees every touch first, so the router can follow the finger itself.
/// It steps aside for a drag that starts at the screen edge (the system's back gesture), that starts out vertical (a scroll), or that a sideways-scrolling view under the finger can still use (a carousel).</summary>
public static class SwipeTouchRouter
{
    private enum State
    {
        Idle,
        Pending,
        Dragging,
    }

    // Weak: a control that was never unregistered must not be kept alive by this static list.
    private static readonly List<WeakReference<ISwipeRouted>> Controls = [];

    private static State _state = State.Idle;
    private static ISwipeRouted? _active;
    private static float _downX;
    private static float _downY;
    private static float _startX;

    internal static void Register(ISwipeRouted control)
    {
        Controls.RemoveAll(reference => !reference.TryGetTarget(out _));
        if (!Controls.Any(reference => reference.TryGetTarget(out var known) && known == control))
            Controls.Add(new WeakReference<ISwipeRouted>(control));
    }

    internal static void Unregister(ISwipeRouted control)
    {
        Controls.RemoveAll(reference => !reference.TryGetTarget(out var known) || known == control);
        if (_active == control)
            Reset();
    }

    /// <summary>Call from the activity's <c>DispatchTouchEvent</c>: <c>if (SwipeTouchRouter.Handle(this, e, cancel => base.DispatchTouchEvent(cancel))) return true;</c>. True when the router took the event (the rest of a drag it follows); false lets it through to the views.</summary>
    public static bool Handle(Activity activity, MotionEvent e, Func<MotionEvent, bool> dispatch)
    {
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                // Noted before anything handles it: a swipe asks where its finger started, to leave the system's edge back gesture alone.
                EdgeSwipeGuard.RecordDown(e.RawX);
                Reset();
                if (e.PointerCount == 1 && !EdgeSwipeGuard.StartedAtEdge() && FindControl(e.RawX, e.RawY) is { } control)
                {
                    _active = control;
                    _downX = e.RawX;
                    _downY = e.RawY;
                    _state = State.Pending;
                }

                return false;

            case MotionEventActions.PointerDown:
                // A second finger: not a swipe.
                return EndDrag(cancelled: true);

            case MotionEventActions.Move:
                return OnMove(activity, e, dispatch);

            case MotionEventActions.Up:
                return EndDrag(cancelled: false, e.RawX);

            case MotionEventActions.Cancel:
                return EndDrag(cancelled: true);

            default:
                return _state == State.Dragging;
        }
    }

    private static bool OnMove(Activity activity, MotionEvent e, Func<MotionEvent, bool> dispatch)
    {
        if (_active is not { } control)
            return false;

        var density = Density(activity);
        if (_state == State.Pending)
        {
            var dx = (e.RawX - _downX) / density;
            var dy = (e.RawY - _downY) / density;
            var axis = DragRules.RoutedAxis(dx, dy);
            if (axis == DragAxis.Undecided)
                return false;

            // Up or down first: a scroll, leave it to the list. Sideways but a carousel under the finger can still scroll that way: leave it to the carousel.
            if (axis != DragAxis.Horizontal || ScrollsSidewaysAt(control.SwipeZone?.Handler?.PlatformView as global::Android.Views.View, (int)e.RawX, (int)e.RawY, dx < 0 ? 1 : -1) || !control.TryBeginDrag())
            {
                Reset();
                return false;
            }

            // The views under the finger are told the touch is over, so a row does not stay pressed or a list start scrolling while the content moves.
            if (MotionEvent.Obtain(e) is { } cancel)
            {
                cancel.Action = MotionEventActions.Cancel;
                dispatch(cancel);
                cancel.Recycle();
            }

            _startX = e.RawX;
            _state = State.Dragging;
        }

        if (_state != State.Dragging)
            return false;

        control.DragTo((e.RawX - _startX) / density);
        return true;
    }

    private static bool EndDrag(bool cancelled, float rawX = 0)
    {
        var dragging = _state == State.Dragging;
        if (dragging && _active is { } control)
            control.EndDrag(cancelled ? 0 : (rawX - _startX) / Density(null));

        Reset();
        return dragging;
    }

    private static void Reset()
    {
        _state = State.Idle;
        _active = null;
    }

    private static float Density(Activity? activity) => (activity ?? global::Microsoft.Maui.ApplicationModel.Platform.CurrentActivity)?.Resources?.DisplayMetrics?.Density is { } density and > 0 ? density : 1;

    /// <summary>Whether something in the zone, or drawn over it, can still scroll that way. What lies behind the zone does not count: a page under an open full-screen layer stays visible to Android.</summary>
    private static bool ScrollsSidewaysAt(global::Android.Views.View? zone, int x, int y, int direction)
    {
        if (CanScrollSideways(zone, x, y, direction))
            return true;

        for (var branch = zone; branch?.Parent is ViewGroup parent; branch = parent)
        {
            // Later children are drawn over earlier ones.
            for (var i = parent.IndexOfChild(branch) + 1; i < parent.ChildCount; i++)
            {
                if (CanScrollSideways(parent.GetChildAt(i), x, y, direction))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether any visible view under the finger (not only the topmost: an overlay or wrapper can sit over a sideways list) can still scroll that way.</summary>
    private static bool CanScrollSideways(global::Android.Views.View? view, int x, int y, int direction)
    {
        if (view is null || view.Visibility != ViewStates.Visible)
            return false;

        var location = new int[2];
        view.GetLocationOnScreen(location);
        if (x < location[0] || x >= location[0] + view.Width || y < location[1] || y >= location[1] + view.Height)
            return false;

        // Only views a finger scrolls sideways count; Shell's page pager (a ViewPager2 holding a RecyclerView) says it can scroll for its page order, not for the finger.
        // A slider (seek bar) is dragged sideways by the finger too.
        if (view is global::Android.Widget.AbsSeekBar)
            return true;

        var scrolls = view is global::Android.Widget.HorizontalScrollView || view is AndroidX.RecyclerView.Widget.RecyclerView { } list && list.GetLayoutManager()?.CanScrollHorizontally() == true;
        if (scrolls && view.Parent is not AndroidX.ViewPager2.Widget.ViewPager2 && view.CanScrollHorizontally(direction))
            return true;

        if (view is not ViewGroup group)
            return false;

        for (var i = 0; i < group.ChildCount; i++)
        {
            if (CanScrollSideways(group.GetChildAt(i), x, y, direction))
                return true;
        }

        return false;
    }

    /// <summary>The control whose content is on screen under this point.</summary>
    private static ISwipeRouted? FindControl(float rawX, float rawY)
    {
        foreach (var reference in Controls)
        {
            if (!reference.TryGetTarget(out var control) || control.SwipeZone?.Handler?.PlatformView is not global::Android.Views.View target || !target.IsShown)
                continue;

            var location = new int[2];
            target.GetLocationOnScreen(location);
            if (rawX >= location[0] && rawX < location[0] + target.Width && rawY >= location[1] && rawY < location[1] + target.Height)
                return control;
        }

        return null;
    }
}
