using System.Diagnostics;
using System.Windows.Input;
using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Theme;

namespace MyToolkit.Gestures;

/// <summary>The sideways skip of <see cref="DragArea"/>.</summary>
public sealed partial class DragArea
{
    private bool CanSkip(double dx) => dx < 0 ? CanSwipeNext : CanSwipePrevious;

    private double SkipExtent => Math.Max(1, Source?.Width ?? 0);

    private void FollowSkip(double dx)
    {
        var canSwipe = CanSkip(dx);
        var extent = SkipExtent;
        var offset = Rules.Follow(dx, canSwipe, extent);
        var progress = canSwipe ? DragRules.Progress(dx, Rules.CommitDistance(extent)) : 0;
        foreach (var target in Targets())
        {
            target.TranslationX = offset;
            target.Opacity = 1 - 0.4 * progress;
        }

        ShowHint(dx < 0, progress);
        TickWhenCrossed(progress >= 1);
    }

    private async Task<DragOutcome> FinishSkipAsync(DragRelease release)
    {
        var towardsNext = release.X < 0;
        var canSwipe = CanSkip(release.X);
        if (canSwipe && Rules.ShouldCommit(Math.Abs(release.X), release.VelocityAlongX, Rules.CommitDistance(SkipExtent)))
        {
            await SkipAsync(towardsNext);
            return towardsNext ? DragOutcome.Next : DragOutcome.Previous;
        }

        await RestSkipAsync();
        return canSwipe ? DragOutcome.Cancelled : DragOutcome.NoMore;
    }

    // The content leaves the way the finger was going, the next one comes in from the other side.
    private async Task SkipAsync(bool towardsNext)
    {
        _skipping = true;
        try
        {
            Hide();
            DragCommitted?.Invoke(this, DragKind.Skip);
            var targets = Targets();
            var width = SkipExtent;
            var sign = towardsNext ? -1 : 1;
            if (!Motion.Reduced)
                await Task.WhenAll(targets.SelectMany(target => new[] { target.TranslateToAsync(sign * width * SkipLeaveShare, 0, SlideOutMilliseconds, Easing.CubicIn), target.FadeToAsync(0, SlideOutMilliseconds) }).ToArray());

            var before = ContentKey;
            Run(towardsNext ? NextCommand : PreviousCommand);

            // The new content arrives a moment after the command: sliding in before that shows the old one again.
            await PropertyChangeWait.UntilAsync(this, nameof(ContentKey), () => ContentKey != before, ContentChangeTimeoutMilliseconds);
            if (Motion.Reduced)
                return;

            foreach (var target in targets)
            {
                target.TranslationX = -sign * width * SkipEnterShare;
                target.Opacity = 0;
            }

            await Task.WhenAll(targets.SelectMany(target => new[] { target.TranslateToAsync(0, 0, SlideInMilliseconds, Easing.CubicOut), target.FadeToAsync(1, SlideInMilliseconds) }).ToArray());
        }
        finally
        {
            Reset();
            _skipping = false;
        }
    }

    private async Task RestSkipAsync()
    {
        Hide();
        var all = AllTargets();
        if (!await RestAsync(all))
            ResetViews(all);
    }

    private static void ResetViews(IReadOnlyList<VisualElement> views)
    {
        foreach (var view in views)
        {
            view.CancelAnimations();
            view.TranslationX = 0;
            view.TranslationY = 0;
            view.Opacity = 1;
        }
    }

    // The glyph sits on the edge the views are dragged away from: dragging left (towards next) it is on the right. End and Start follow the flow direction; the side is physical.
    private void ShowHint(bool towardsNext, double progress)
    {
        if (progress <= 0)
        {
            Hide();
            return;
        }

        var rightToLeft = ((IVisualElementController)this).EffectiveFlowDirection.HasFlag(EffectiveFlowDirection.RightToLeft);
        HorizontalOptions = towardsNext != rightToLeft ? LayoutOptions.End : LayoutOptions.Start;
        _glyph.Text = towardsNext ? NextGlyph : PreviousGlyph;
        IsVisible = true;
        Opacity = progress;
        Scale = 0.7 + 0.3 * progress;
    }
}
