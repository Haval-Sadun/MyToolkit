namespace MyToolkit.Gestures;

/// <summary>The direction a drag has been decided to go.</summary>
public enum SwipeAxis
{
    Undecided,
    Horizontal,
    Vertical,
}

/// <summary>When a drag counts as sideways or vertical, how far the dragged view follows the finger, and what counts as a deliberate swipe (far enough, or fast enough). Pure and platform-free; the screen only moves things.</summary>
/// <param name="AxisLockDistance">How far (dip) a drag must go before its direction is decided; until then nothing moves, so a tap or a wobble does nothing.</param>
/// <param name="AxisDominance">The main direction must be this many times the other one to win; a close diagonal stays undecided a little longer.</param>
/// <param name="MinimumFlickDistance">A fast flick counts even when short, but never a tiny movement: at least this far (dip).</param>
/// <param name="FlickVelocity">A flick this fast (dip per second) commits a swipe that did not go far enough.</param>
/// <param name="FollowRatio">The view follows the finger at this share of the distance, so the swipe feels heavy rather than loose.</param>
/// <param name="ResistanceRatio">Where there is nothing to swipe to, the view still gives a little, at this share of the distance.</param>
/// <param name="ResistanceLimit">The most (dip) the view gives where there is nothing to swipe to.</param>
/// <param name="CommitShare">The share of the view's size a swipe must reach to commit.</param>
/// <param name="MinimumCommitDistance">Never less than this many dip, however small the view.</param>
public sealed record SwipeRules(
    double AxisLockDistance = 12,
    double AxisDominance = 1.2,
    double MinimumFlickDistance = 24,
    double FlickVelocity = 600,
    double FollowRatio = 0.6,
    double ResistanceRatio = 0.25,
    double ResistanceLimit = 40,
    double CommitShare = 0.22,
    double MinimumCommitDistance = 80)
{
    public static readonly SwipeRules Default = new();

    public SwipeAxis DecideAxis(double dx, double dy)
    {
        var horizontal = Math.Abs(dx);
        var vertical = Math.Abs(dy);
        if (Math.Max(horizontal, vertical) < AxisLockDistance)
            return SwipeAxis.Undecided;

        if (horizontal > vertical * AxisDominance)
            return SwipeAxis.Horizontal;

        return vertical > horizontal * AxisDominance ? SwipeAxis.Vertical : SwipeAxis.Undecided;
    }

    /// <summary>The distance a swipe must reach to commit, for a view <paramref name="extent"/> dip long along the drag.</summary>
    public double CommitDistance(double extent) => Math.Max(MinimumCommitDistance, extent * CommitShare);

    /// <summary>Whether a drag that ended <paramref name="distance"/> from where it began, moving at <paramref name="velocity"/> (positive when still heading the same way at release), is a deliberate swipe. A drag brought back to where it started does nothing.</summary>
    public bool ShouldCommit(double distance, double velocity, double commitDistance) => distance >= commitDistance || (distance >= MinimumFlickDistance && velocity >= FlickVelocity);

    /// <summary>How far the view moves for a signed drag of <paramref name="drag"/>: with something to swipe to it follows at <see cref="FollowRatio"/> up to half the extent; without, it resists.</summary>
    public double Follow(double drag, bool canSwipe, double extent)
    {
        if (!canSwipe)
            return Math.Sign(drag) * Math.Min(Math.Abs(drag) * ResistanceRatio, ResistanceLimit);

        return Math.Sign(drag) * Math.Min(Math.Abs(drag) * FollowRatio, extent * 0.5);
    }

    /// <summary>How close the drag is to committing, 0 to 1: drives hints and fades.</summary>
    public static double Progress(double distance, double commitDistance) => commitDistance <= 0 ? 0 : Math.Clamp(Math.Abs(distance) / commitDistance, 0, 1);
}
