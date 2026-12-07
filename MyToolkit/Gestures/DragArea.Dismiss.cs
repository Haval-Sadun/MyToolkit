using System.Diagnostics;
using System.Windows.Input;
using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Theme;

namespace MyToolkit.Gestures;

/// <summary>The dismiss drag of <see cref="DragArea"/>.</summary>
public sealed partial class DragArea
{
    private static double DismissExtentOf(View target, bool vertical) => Math.Max(1, vertical ? target.Height : target.Width);

    private void FollowDismiss(DragAxis axis, double x, double y)
    {
        var target = DismissTarget!;
        var vertical = axis == DragAxis.Vertical;
        var drag = vertical ? y : x;
        var direction = vertical ? (drag < 0 ? DragDirection.Up : DragDirection.Down) : (drag < 0 ? DragDirection.Left : DragDirection.Right);
        var allowed = (DismissDirections & direction) != 0;
        var distance = allowed ? Math.Abs(drag) : 0;

        // Not a drag yet: it counts from the first bit of movement the way it dismisses.
        if (!_dismissing)
        {
            if (distance <= 0)
                return;

            _dismissing = true;
            _version++;
            target.CancelAnimations();
            HoldLayer(target);
            DragStarted?.Invoke(this, DragKind.Dismiss);
        }

        _dismissDistance = distance;
        var extent = DismissExtentOf(target, vertical);
        var offset = Rules.Follow(allowed ? drag : 0, true, extent, 1);
        var progress = DragRules.Progress(distance, Rules.CommitDistance(extent));
        if (vertical)
            target.TranslationY = offset;
        else
            target.TranslationX = offset;

        target.Opacity = 1 - DragFade * progress;
        TickWhenCrossed(progress >= 1);
        DragChanged?.Invoke(this, new DragProgressEventArgs(DragKind.Dismiss, distance, DragRules.Fraction(distance, extent), Rules.HasReachedCommit(distance, extent)));
    }

    private async Task<DragOutcome> FinishDismissAsync(DragAxis axis, DragRelease release, bool cancelled)
    {
        _dismissing = false;
        var target = DismissTarget;
        if (target is null)
            return DragOutcome.Ignored;

        var version = ++_version;
        var vertical = axis == DragAxis.Vertical;
        var drag = vertical ? release.Y : release.X;
        var direction = vertical ? (drag < 0 ? DragDirection.Up : DragDirection.Down) : (drag < 0 ? DragDirection.Left : DragDirection.Right);
        var distance = (DismissDirections & direction) != 0 ? Math.Max(_dismissDistance, Math.Abs(drag)) : 0;
        var velocity = (DismissDirections & direction) != 0 ? Math.Sign(drag) * (vertical ? release.VelocityY : release.VelocityX) : 0;
        var extent = DismissExtentOf(target, vertical);
        var commit = !cancelled && Rules.Commits(distance, velocity, extent);
        try
        {
            if (commit)
            {
                var goal = Math.Max(extent, distance) * Math.Sign(drag);
                var slide = DragRules.SettleMilliseconds(Math.Max(extent, distance) - distance, velocity, SlideAwayDuration);
                if (!Motion.Reduced && slide > 0)
                    await Task.WhenAll(vertical ? target.TranslateToAsync(0, goal, slide, Easing.CubicIn) : target.TranslateToAsync(goal, 0, slide, Easing.CubicIn), DragFade > 0 ? target.FadeToAsync(0, slide) : Task.CompletedTask);

                if (version != _version)
                    return DragOutcome.Dismissed;

                DragCommitted?.Invoke(this, DragKind.Dismiss);
                Run(DismissCommand);
                ResetViews([target]);
                return DragOutcome.Dismissed;
            }

            var snap = DragRules.SettleMilliseconds(distance, velocity, SnapBackMilliseconds);
            if (Motion.Reduced || snap == 0)
                ResetViews([target]);
            else
                await Task.WhenAll(target.TranslateToAsync(0, 0, snap, Easing.CubicOut), target.FadeToAsync(1, snap));

            if (version == _version)
                DragSettled?.Invoke(this, DragKind.Dismiss);

            return DragOutcome.Cancelled;
        }
        finally
        {
            ReleaseLayer(target);
            if (version == _version)
                DragEnded?.Invoke(this, new DragEndedEventArgs(DragKind.Dismiss, commit));
        }
    }
}
