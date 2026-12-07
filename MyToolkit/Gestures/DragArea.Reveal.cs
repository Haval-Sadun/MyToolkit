using System.Diagnostics;
using System.Windows.Input;
using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Theme;

namespace MyToolkit.Gestures;

/// <summary>The reveal drag of <see cref="DragArea"/>.</summary>
public sealed partial class DragArea
{
    private double RevealLength() => RevealExtent > 0 ? RevealExtent : DragRules.IsVertical(RevealDirection) ? (RevealHost ?? RevealSurface)?.Height ?? 0 : (RevealHost ?? RevealSurface)?.Width ?? 0;

    private void FollowReveal(double along)
    {
        if (!_revealing)
        {
            _revealing = true;
            _revealCommitted = false;
            IsRevealActive = true;
            _version++;
            if (RevealHost is { } host)
            {
                host.CancelAnimations();
                host.Opacity = 1;
                host.TranslationX = 0;
                host.TranslationY = 0;
            }

            RevealSurface?.CancelAnimations();
            _revealDistance = 0;
            PlaceReveal(0);
            if (RevealHost is { } shown)
                shown.IsVisible = true;

            if (RevealSurface is { } surface)
                HoldLayer(surface);

            DragStarted?.Invoke(this, DragKind.Reveal);
        }

        _revealDistance = along;
        PlaceReveal(along);
        var length = RevealLength();
        DragChanged?.Invoke(this, new DragProgressEventArgs(DragKind.Reveal, along, DragRules.Fraction(along, length), RevealRules.HasReachedCommit(along, length)));
    }

    private void PlaceReveal(double distance)
    {
        if (RevealSurface is not { } surface)
            return;

        var offset = DragRules.Offset(RevealDirection, DragRules.Hidden(distance, RevealLength()));
        if (DragRules.IsVertical(RevealDirection))
        {
            surface.TranslationX = 0;
            surface.TranslationY = offset;
        }
        else
        {
            surface.TranslationX = offset;
            surface.TranslationY = 0;
        }
    }

    private async Task SettleRevealAsync(bool open, double distance, double velocity)
    {
        _revealing = false;
        _revealCommitted = open;
        var version = ++_version;
        if (open)
        {
            DragCommitted?.Invoke(this, DragKind.Reveal);
            Run(RevealCommand);
        }

        // The screen took over inside the handler.
        if (version != _version)
            return;

        var length = RevealLength();
        if (RevealSurface is { } surface && !Motion.Reduced)
        {
            var remaining = open ? DragRules.Hidden(distance, length) : Math.Min(distance, length);
            var milliseconds = DragRules.SettleMilliseconds(remaining, velocity, open ? RevealOpenDuration : SlideAwayDuration);
            if (milliseconds > 0)
            {
                var offset = DragRules.Offset(RevealDirection, open ? 0 : length);
                var easing = open ? Easing.CubicOut : Easing.CubicIn;
                await (DragRules.IsVertical(RevealDirection) ? surface.TranslateToAsync(0, offset, milliseconds, easing) : surface.TranslateToAsync(offset, 0, milliseconds, easing));
            }
        }

        // Dragged again, hidden or interrupted meanwhile: that owner finishes the job.
        if (version != _version)
            return;

        FinishReveal(open);
    }

    // Turned back the other way: no animation, no commit.
    private void CancelRevealNow()
    {
        _revealing = false;
        _version++;
        FinishReveal(false);
    }

    private void FinishReveal(bool open)
    {
        if (RevealSurface is { } surface)
        {
            surface.TranslationX = 0;
            surface.TranslationY = 0;
            ReleaseLayer(surface);
        }

        if (!open && RevealHost is { } host)
            host.IsVisible = false;

        IsRevealActive = false;
        if (!open)
            DragSettled?.Invoke(this, DragKind.Reveal);

        DragEnded?.Invoke(this, new DragEndedEventArgs(DragKind.Reveal, open));
    }
}
