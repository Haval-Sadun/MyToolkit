using System.Diagnostics;

namespace MyToolkit.Gestures;

/// <summary>The ways a drag can go; the flags say which ones a feature answers to (a sheet is dismissed downwards, a skip goes both ways sideways).</summary>
[Flags]
public enum DragDirection
{
    None = 0,
    Left = 1,
    Right = 2,
    Up = 4,
    Down = 8,
    Horizontal = Left | Right,
    Vertical = Up | Down,
}

/// <summary>The direction a drag has been decided to go.</summary>
public enum DragAxis
{
    Undecided,
    Horizontal,
    Vertical,
}

/// <summary>The phase of a pan, as the platform reports it.</summary>
public enum PanPhase
{
    Started,
    Running,
    Completed,
    Canceled,
}

/// <summary>What one pan event meant for the screen.</summary>
public enum DragStep
{
    Started,
    Moved,
    Released,
    Canceled,
}

/// <summary>Where the finger ended and how fast it was going at release (dip, dip per second; signed).</summary>
public readonly record struct DragRelease(double X, double Y, double VelocityX, double VelocityY)
{
    /// <summary>Speed along the way the finger went sideways: positive while still heading that way at release.</summary>
    public double VelocityAlongX => VelocityX * Math.Sign(X);

    /// <summary>Speed along the way the finger went vertically: positive while still heading that way at release.</summary>
    public double VelocityAlongY => VelocityY * Math.Sign(Y);
}

/// <summary>
/// Every number and decision behind <c>DragArea</c> (skip, dismiss, reveal): when a drag counts as sideways or vertical, how far the dragged view follows the finger, and when a release commits (far enough, or fast enough). Pure and platform-free; the screen only moves things.
/// </summary>
/// <param name="AxisLockDistance">How far (dip) a drag must go before its direction is decided; until then nothing moves, so a tap or a wobble does nothing.</param>
/// <param name="AxisDominance">The main direction must be this many times the other one to win; a close diagonal stays undecided a little longer.</param>
/// <param name="MinimumFlickDistance">A fast flick counts even when short, but never a tiny movement: at least this far (dip).</param>
/// <param name="FlickVelocity">A flick this fast (dip per second) commits a drag that did not go far enough.</param>
/// <param name="FollowRatio">The view follows the finger at this share of the distance, so the drag feels heavy rather than loose (1 for a sheet that sticks to the finger).</param>
/// <param name="ResistanceRatio">Where there is nothing to swipe to, the view still gives a little, at this share of the distance.</param>
/// <param name="ResistanceLimit">The most (dip) the view gives where there is nothing to swipe to.</param>
/// <param name="CommitShare">The share of the view's size a drag must reach to commit.</param>
/// <param name="MinimumCommitDistance">Never less than this many dip, however small the view.</param>
public sealed record DragRules(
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
    public static readonly DragRules Default = new();

    public static bool IsVertical(DragDirection direction) => (direction & DragDirection.Vertical) != 0 && (direction & DragDirection.Horizontal) == 0;

    /// <summary>+1 for a drag towards the bottom or the right, -1 for up and left.</summary>
    public static int Sign(DragDirection direction) => (direction & (DragDirection.Down | DragDirection.Right)) != 0 ? 1 : -1;

    /// <summary>The part of a drag (or of a speed) that goes the way of <paramref name="direction"/>: positive along it, negative when the finger went back the other way.</summary>
    public static double Along(DragDirection direction, double x, double y) => Sign(direction) * (IsVertical(direction) ? y : x);

    /// <summary>The axis for a platform router that follows raw touches: 10 dip to decide, sideways only when clearly so (1.5x).</summary>
    public static DragAxis RoutedAxis(double dx, double dy)
    {
        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) < 10)
            return DragAxis.Undecided;

        return Math.Abs(dx) > Math.Abs(dy) * 1.5 ? DragAxis.Horizontal : DragAxis.Vertical;
    }

    public DragAxis DecideAxis(double dx, double dy)
    {
        var horizontal = Math.Abs(dx);
        var vertical = Math.Abs(dy);
        if (Math.Max(horizontal, vertical) < AxisLockDistance)
            return DragAxis.Undecided;

        if (horizontal > vertical * AxisDominance)
            return DragAxis.Horizontal;

        return vertical > horizontal * AxisDominance ? DragAxis.Vertical : DragAxis.Undecided;
    }

    /// <summary>The distance a drag must reach to commit, for a view <paramref name="extent"/> dip long along the drag.</summary>
    public double CommitDistance(double extent) => Math.Max(MinimumCommitDistance, extent * CommitShare);

    /// <summary>Whether a drag that ended <paramref name="distance"/> from where it began, moving at <paramref name="velocity"/> (positive while still heading the same way at release), commits. A drag brought back to where it started does nothing.</summary>
    public bool ShouldCommit(double distance, double velocity, double commitDistance) => distance >= commitDistance || (distance >= MinimumFlickDistance && velocity >= FlickVelocity);

    /// <summary>The same for a view <paramref name="extent"/> dip long; a drag of nothing never commits, however small the commit distance.</summary>
    public bool Commits(double distance, double velocity, double extent) => distance > 0 && (HasReachedCommit(distance, extent) || (distance >= MinimumFlickDistance && velocity >= FlickVelocity));

    /// <summary>Whether letting go now would commit by distance alone (a flick can also commit).</summary>
    public bool HasReachedCommit(double distance, double extent) => CommitDistance(extent) is var commit && commit > 0 && distance >= commit;

    /// <summary>How far the view moves for a signed drag of <paramref name="drag"/>: with something to swipe to it follows at <see cref="FollowRatio"/> up to <paramref name="limit"/> of the extent; without, it resists.</summary>
    public double Follow(double drag, bool canSwipe, double extent, double limit = 0.5)
    {
        if (!canSwipe)
            return Math.Sign(drag) * Math.Min(Math.Abs(drag) * ResistanceRatio, ResistanceLimit);

        return Math.Sign(drag) * Math.Min(Math.Abs(drag) * FollowRatio, extent * limit);
    }

    /// <summary>How close the drag is to committing, 0 to 1: drives hints and fades.</summary>
    public static double Progress(double distance, double commitDistance) => commitDistance <= 0 ? 0 : Math.Clamp(Math.Abs(distance) / commitDistance, 0, 1);

    /// <summary>How far through its own size the view has been dragged, 0 to 1 (0 when its size is not known yet).</summary>
    public static double Fraction(double distance, double extent) => extent <= 0 ? 0 : Math.Clamp(distance / extent, 0, 1);

    /// <summary>How far a view still sits from its place (dip, never negative) after a drag of <paramref name="distance"/>; for a view dragged in.</summary>
    public static double Hidden(double distance, double extent) => Math.Clamp(extent - distance, 0, Math.Max(0, extent));

    /// <summary>The translation of a view dragged in that is <paramref name="hidden"/> dip short of its place, on the axis of the drag: it waits beyond the edge the finger is moving away from.</summary>
    public static double Offset(DragDirection direction, double hidden) => -Sign(direction) * hidden;

    /// <summary>How long the rest of a move takes, in ms: as fast as the finger was going (a flick finishes quickly, a slow drag gently), never longer than <paramref name="maxMilliseconds"/> and never an abrupt jump.</summary>
    public static uint SettleMilliseconds(double remaining, double velocity, uint maxMilliseconds)
    {
        const double SlowestSpeed = 900;
        const double ShortestMilliseconds = 120;
        if (remaining <= 0)
            return 0;

        var milliseconds = remaining / Math.Max(Math.Abs(velocity), SlowestSpeed) * 1000;
        return (uint)Math.Round(Math.Clamp(milliseconds, Math.Min(ShortestMilliseconds, maxMilliseconds), maxMilliseconds));
    }
}

/// <summary>How fast a finger is moving along one axis, from the last few move events: the pan gesture reports positions but no speed. Timestamps are passed in, so tests control the clock.</summary>
public sealed class PanVelocityTracker
{
    // Only the last moments say how the finger moves at release.
    private const double WindowSeconds = 0.12;

    // A finger reports at most about 120 moves a second, so this covers the window; older moves are dropped as new ones arrive, however long the finger is held.
    private const int MaxSamples = 24;

    private readonly List<(double Position, long Ticks)> _samples = new(MaxSamples + 1);

    public void Reset() => _samples.Clear();

    public void Add(double position, long ticks)
    {
        if (_samples.Count == MaxSamples)
            _samples.RemoveAt(0);

        _samples.Add((position, ticks));
    }

    /// <summary>Signed dip per second up to <paramref name="nowTicks"/>; 0 when there is too little to tell.</summary>
    public double Velocity(long nowTicks, long ticksPerSecond)
    {
        var windowTicks = (long)(WindowSeconds * ticksPerSecond);
        var first = -1;
        for (var i = 0; i < _samples.Count; i++)
        {
            if (nowTicks - _samples[i].Ticks <= windowTicks)
            {
                first = i;
                break;
            }
        }

        if (first < 0 || first >= _samples.Count - 1)
            return 0;

        var last = _samples[^1];
        var seconds = (last.Ticks - _samples[first].Ticks) / (double)ticksPerSecond;
        return seconds <= 0 ? 0 : (last.Position - _samples[first].Position) / seconds;
    }
}

/// <summary>The state of one drag: totals, axis lock, velocity and the point of no return. Feed it every pan event; the screen reacts to the step it returns. Platform-free, with timestamps passed in so tests control the clock.</summary>
public sealed class DragGesture
{
    private readonly DragRules _rules;
    private readonly long _ticksPerSecond;
    private readonly PanVelocityTracker _trackX = new();
    private readonly PanVelocityTracker _trackY = new();
    private double _x;
    private double _y;
    private bool _crossed;

    public DragGesture(DragRules? rules = null, long? ticksPerSecond = null)
    {
        _rules = rules ?? DragRules.Default;
        _ticksPerSecond = ticksPerSecond ?? Stopwatch.Frequency;
    }

    /// <summary>Undecided until the drag goes far enough; then fixed for the rest of the drag.</summary>
    public DragAxis Axis { get; private set; }

    /// <summary>The last total reported while the finger moved.</summary>
    public double X => _x;

    /// <summary>The last total reported while the finger moved.</summary>
    public double Y => _y;

    /// <summary>Valid after a <see cref="DragStep.Released"/> step.</summary>
    public DragRelease Release { get; private set; }

    /// <summary>Feeds one pan event; <paramref name="ticks"/> is the event time (Stopwatch ticks).</summary>
    public DragStep Update(PanPhase phase, double totalX, double totalY, long ticks)
    {
        switch (phase)
        {
            case PanPhase.Started:
                Reset();
                return DragStep.Started;

            case PanPhase.Running:
                _x = totalX;
                _y = totalY;
                _trackX.Add(totalX, ticks);
                _trackY.Add(totalY, ticks);
                if (Axis == DragAxis.Undecided)
                    Axis = _rules.DecideAxis(totalX, totalY);

                return DragStep.Moved;

            case PanPhase.Completed:
                // Android may report 0 totals on Completed, so the last running values count too.
                var x = Math.Abs(totalX) >= Math.Abs(_x) ? totalX : _x;
                var y = Math.Abs(totalY) >= Math.Abs(_y) ? totalY : _y;
                Release = new DragRelease(x, y, _trackX.Velocity(ticks, _ticksPerSecond), _trackY.Velocity(ticks, _ticksPerSecond));
                return DragStep.Released;

            default:
                Release = default;
                return DragStep.Canceled;
        }
    }

    /// <summary>True once, as the drag reaches the point where releasing will count, and again if it is dragged back across and out again.</summary>
    public bool Cross(bool reached)
    {
        var rising = reached && !_crossed;
        _crossed = reached;
        return rising;
    }

    /// <summary>Re-arms the tick, for a drag that is not a pan but shares the haptic.</summary>
    public void ResetCross() => _crossed = false;

    private void Reset()
    {
        Axis = DragAxis.Undecided;
        _x = 0;
        _y = 0;
        _crossed = false;
        _trackX.Reset();
        _trackY.Reset();
        Release = default;
    }
}
