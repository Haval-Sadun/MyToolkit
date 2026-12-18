using Android.Content;
using Android.Views;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using MyToolkit.Services.Popups;

namespace MyToolkit.Platforms.Android;

/// <summary>Gives <see cref="SheetSurface"/> a native view that takes a clearly downward drag before any child sees it (a MAUI pan on a parent never hears a drag a row or list already took).</summary>
internal sealed class SheetSurfaceHandler : ContentViewHandler
{
    protected override ContentViewGroup CreatePlatformView()
    {
        return new SheetSurfaceGroup(Context) { CrossPlatformLayout = VirtualView as ICrossPlatformLayout };
    }

    private sealed class SheetSurfaceGroup(Context context) : ContentViewGroup(context)
    {
        // Past this a movement is a drag, not a tap; mostly vertical keeps sliders and sideways lists theirs.
        private const double SlopDp = 8;
        private const double VerticalBias = 1.5;

        // Raw positions of the last moments: the view moves with the finger, so its own coordinates give no speed.
        private readonly List<(long Time, float Y)> _samples = [];
        private float _downX;
        private float _downY;
        private bool _claimed;

        // Dispatch, not intercept: a child that asked its parents not to intercept (a touch behavior) is still cancelled when the drag starts.
        public override bool DispatchTouchEvent(MotionEvent? e)
        {
            if (e is null)
                return false;

            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                    Begin(e);
                    // Always take the touch: a bare spot (the handle) has no child to take it, and a group that declines never sees the moves that follow.
                    base.DispatchTouchEvent(e);
                    return true;

                case MotionEventActions.Move:
                    Sample(e);
                    if (!_claimed && TryClaim(e))
                        CancelChildren(e);

                    if (!_claimed)
                        return base.DispatchTouchEvent(e);

                    Owner?.Dragged?.Invoke(Math.Max(0, (e.RawY - _downY) / Density));
                    return true;

                case MotionEventActions.Up or MotionEventActions.Cancel:
                    var claimed = _claimed;
                    End(e, e.ActionMasked == MotionEventActions.Cancel);
                    return claimed || base.DispatchTouchEvent(e);
            }

            return _claimed || base.DispatchTouchEvent(e);
        }

        private void CancelChildren(MotionEvent e)
        {
            if (MotionEvent.Obtain(e) is not { } cancel)
                return;

            cancel.Action = MotionEventActions.Cancel;
            base.DispatchTouchEvent(cancel);
            cancel.Recycle();
        }

        private SheetSurface? Owner => CrossPlatformLayout as SheetSurface;

        private float Density => Resources?.DisplayMetrics?.Density is { } density and > 0 ? density : 1;

        private void Begin(MotionEvent e)
        {
            _samples.Clear();
            Sample(e);
            _downX = e.RawX;
            _downY = e.RawY;
            _claimed = false;
        }

        private void Sample(MotionEvent e)
        {
            _samples.Add((e.EventTime, e.RawY));
            if (_samples.Count > 8)
                _samples.RemoveAt(0);
        }

        private bool TryClaim(MotionEvent e)
        {
            var dx = (e.RawX - _downX) / Density;
            var dy = (e.RawY - _downY) / Density;
            if (dy < SlopDp || dy < Math.Abs(dx) * VerticalBias || Owner?.CanDrag?.Invoke() == false)
                return false;

            _claimed = true;
            Parent?.RequestDisallowInterceptTouchEvent(true);
            return true;
        }

        private void End(MotionEvent e, bool cancelled)
        {
            var wasClaimed = _claimed;
            _claimed = false;
            var speed = SpeedDp();
            _samples.Clear();
            if (wasClaimed)
                Owner?.Released?.Invoke(Math.Max(0, (e.RawY - _downY) / Density), speed, cancelled);
        }

        // Downward dp/s over the last ~100 ms.
        private double SpeedDp()
        {
            if (_samples.Count < 2)
                return 0;

            var last = _samples[^1];
            var first = last;
            foreach (var sample in _samples)
            {
                if (last.Time - sample.Time > 100)
                    continue;

                first = sample;
                break;
            }

            var span = last.Time - first.Time;
            return span <= 0 ? 0 : (last.Y - first.Y) / span * 1000 / Density;
        }
    }
}
