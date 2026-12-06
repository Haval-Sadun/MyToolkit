using MyToolkit.Theme;

namespace MyToolkit.Gestures;

/// <summary>The animations around a swipe, over the views the drag moved: slide out, swap, slide in; snap back; reset. All honour <see cref="Motion.Reduced"/>.</summary>
public static class SwipeAnimator
{
    public const uint SlideOutMilliseconds = 120;
    public const uint SlideInMilliseconds = 220;
    public const uint SnapBackMilliseconds = 180;
    public const uint SlideOffMilliseconds = 160;

    /// <summary>How long a committed swipe waits for the model to show the new content before sliding it in.</summary>
    public const int ContentChangeTimeoutMilliseconds = 700;

    // How far the old content leaves, and how far from the other side the new one starts, as shares of the width.
    private const double LeaveShare = 0.35;
    private const double EnterShare = 0.25;

    public static void CancelAll(IReadOnlyList<VisualElement> targets)
    {
        foreach (var target in targets)
            target.CancelAnimations();
    }

    /// <summary>Stops the animations and puts every view back at its sideways start and full opacity, at once. A view the page resets conditionally (a dragged-open root) is not passed.</summary>
    public static void Reset(IReadOnlyList<VisualElement> targets)
    {
        CancelAll(targets);
        foreach (var target in targets)
        {
            target.TranslationX = 0;
            target.Opacity = 1;
        }
    }

    /// <summary>Everything the drag moved glides back. False when motion is reduced and nothing was animated: the caller resets.</summary>
    public static async Task<bool> RestAsync(IReadOnlyList<VisualElement> targets)
    {
        if (Motion.Reduced)
            return false;

        await Task.WhenAll(targets.SelectMany(target => new[] { target.TranslateToAsync(0, 0, SnapBackMilliseconds, Easing.CubicOut), target.FadeToAsync(1, SnapBackMilliseconds) }).ToArray());
        return true;
    }

    /// <summary>The whole view leaves the way the finger was going, faded out; the caller then removes or resets it.</summary>
    public static Task SlideOffAsync(VisualElement target, double width, bool towardsNext) => Task.WhenAll(target.TranslateToAsync((towardsNext ? -1 : 1) * width, 0, SlideOffMilliseconds, Easing.CubicIn), target.FadeToAsync(0, SlideOffMilliseconds));

    /// <summary>The content leaves the way the finger was going, <paramref name="swap"/> brings the new one, which comes in from the other side. The caller resets the views afterwards.</summary>
    public static async Task SlideSwapAsync(IReadOnlyList<VisualElement> targets, double width, bool towardsNext, Func<Task> swap)
    {
        var sign = towardsNext ? -1 : 1;
        if (!Motion.Reduced)
            await Task.WhenAll(targets.SelectMany(target => new[] { target.TranslateToAsync(sign * width * LeaveShare, 0, SlideOutMilliseconds, Easing.CubicIn), target.FadeToAsync(0, SlideOutMilliseconds) }).ToArray());

        await swap();
        if (Motion.Reduced)
            return;

        foreach (var target in targets)
        {
            target.TranslationX = -sign * width * EnterShare;
            target.Opacity = 0;
        }

        await Task.WhenAll(targets.SelectMany(target => new[] { target.TranslateToAsync(0, 0, SlideInMilliseconds, Easing.CubicOut), target.FadeToAsync(1, SlideInMilliseconds) }).ToArray());
    }
}
