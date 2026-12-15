using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using MyToolkit.Gestures;

namespace MyToolkit.Platforms.Windows;

/// <summary>The Windows twin of the Android swipe router: follows a sideways pointer drag itself, since a scroll viewer inside the zone swallows it.</summary>
internal static class SwipePointerRouter
{
    private static readonly Dictionary<ISwipeRouted, Hook> Hooks = [];

    public static void Register(ISwipeRouted control)
    {
        if (Hooks.ContainsKey(control) || control.SwipeZone?.Handler?.PlatformView is not FrameworkElement element)
            return;

        var hook = new Hook(control, element);
        hook.Attach();
        Hooks[control] = hook;
    }

    public static void Unregister(ISwipeRouted control)
    {
        if (Hooks.Remove(control, out var hook))
            hook.Detach();
    }

    private sealed class Hook
    {
        private readonly PointerEventHandler _onPressed;
        private readonly PointerEventHandler _onMoved;
        private readonly PointerEventHandler _onReleased;
        private readonly PointerEventHandler _onCanceled;
        private bool _tracking;
        private bool _dragging;
        private uint _pointerId;
        private double _downX;
        private double _downY;

        private readonly ISwipeRouted control;
        private readonly FrameworkElement element;

        public Hook(ISwipeRouted control, FrameworkElement element)
        {
            this.control = control;
            this.element = element;
            _onPressed = OnPressed;
            _onMoved = OnMoved;
            _onReleased = OnReleased;
            _onCanceled = OnCanceled;
        }

        public void Attach()
        {
            element.AddHandler(UIElement.PointerPressedEvent, _onPressed, true);
            element.AddHandler(UIElement.PointerMovedEvent, _onMoved, true);
            element.AddHandler(UIElement.PointerReleasedEvent, _onReleased, true);
            element.AddHandler(UIElement.PointerCanceledEvent, _onCanceled, true);
            element.AddHandler(UIElement.PointerCaptureLostEvent, _onCanceled, true);
        }

        public void Detach()
        {
            element.RemoveHandler(UIElement.PointerPressedEvent, _onPressed);
            element.RemoveHandler(UIElement.PointerMovedEvent, _onMoved);
            element.RemoveHandler(UIElement.PointerReleasedEvent, _onReleased);
            element.RemoveHandler(UIElement.PointerCanceledEvent, _onCanceled);
            element.RemoveHandler(UIElement.PointerCaptureLostEvent, _onCanceled);
            Reset(cancel: true);
        }

        private void OnPressed(object sender, PointerRoutedEventArgs e)
        {
            var point = e.GetCurrentPoint(element);
            if (e.Pointer.PointerDeviceType == PointerDeviceType.Mouse && !point.Properties.IsLeftButtonPressed)
                return;

            Reset(cancel: true);

            // A slider or a sideways scroller under the finger moves sideways itself: not a swipe.
            if (WantsHorizontal(e.OriginalSource as DependencyObject))
                return;

            _tracking = true;
            _pointerId = e.Pointer.PointerId;
            _downX = point.Position.X;
            _downY = point.Position.Y;
        }

        private bool WantsHorizontal(DependencyObject? node)
        {
            for (; node is not null && !ReferenceEquals(node, element); node = VisualTreeHelper.GetParent(node))
            {
                if (node is Microsoft.UI.Xaml.Controls.Slider || node is ScrollViewer { ScrollableWidth: > 0 })
                    return true;
            }

            return false;
        }

        private void OnMoved(object sender, PointerRoutedEventArgs e)
        {
            if (!_tracking || e.Pointer.PointerId != _pointerId)
                return;

            var point = e.GetCurrentPoint(element).Position;
            var dx = point.X - _downX;
            var dy = point.Y - _downY;
            if (!_dragging)
            {
                var axis = DragRules.RoutedAxis(dx, dy);
                if (axis == DragAxis.Undecided)
                    return;

                // Up or down first: a scroll, left to the child.
                if (axis != DragAxis.Horizontal || !control.TryBeginDrag())
                {
                    _tracking = false;
                    return;
                }

                // The children are told the pointer is gone, so a list stops scrolling while the content moves.
                element.CapturePointer(e.Pointer);
                _dragging = true;
            }

            control.DragTo(dx);
            e.Handled = true;
        }

        private void OnReleased(object sender, PointerRoutedEventArgs e)
        {
            if (!_dragging || e.Pointer.PointerId != _pointerId)
            {
                _tracking = false;
                return;
            }

            var dx = e.GetCurrentPoint(element).Position.X - _downX;
            _tracking = false;
            _dragging = false;
            element.ReleasePointerCapture(e.Pointer);
            control.EndDrag(dx);
            e.Handled = true;
        }

        private void OnCanceled(object sender, PointerRoutedEventArgs e)
        {
            if (e.Pointer.PointerId == _pointerId)
                Reset(cancel: true);
        }

        private void Reset(bool cancel)
        {
            var wasDragging = _dragging;
            _tracking = false;
            _dragging = false;
            if (wasDragging && cancel)
                control.EndDrag(0);
        }
    }
}
