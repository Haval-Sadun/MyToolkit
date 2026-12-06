using System.Diagnostics;
using MyToolkit.Behaviors;

namespace MyToolkit.Gestures;

/// <summary>The phase of a pan, as the platform reports it.</summary>
public enum PanPhase
{
    Started,
    Running,
    Completed,
    Canceled,
}

/// <summary>What one pan event meant for the screen.</summary>
public enum SwipeStep
{
    Started,
    Moved,
    Released,
    Canceled,
}

/// <summary>Where the finger ended and how fast it was going at release (dip, dip per second; signed).</summary>
public readonly record struct SwipeRelease(double X, double Y, double VelocityX, double VelocityY)
{
    /// <summary>Speed along the way the finger went sideways: positive while still heading that way at release.</summary>
    public double VelocityAlongX => VelocityX * Math.Sign(X);

    /// <summary>Speed along the way the finger went vertically: positive while still heading that way at release.</summary>
    public double VelocityAlongY => VelocityY * Math.Sign(Y);
}

/// <summary>The state of one swipe: totals, axis lock, velocity and the point of no return. Feed it every pan event; the screen reacts to the step it returns. Platform-free, with timestamps passed in so tests control the clock.</summary>
public sealed class SwipeGesture
{
    private readonly SwipeRules _rules;
    private readonly long _ticksPerSecond;
    private readonly PanVelocityTracker _trackX = new();
    private readonly PanVelocityTracker _trackY = new();
    private double _x;
    private double _y;
    private bool _crossed;

    public SwipeGesture(SwipeRules? rules = null, long? ticksPerSecond = null)
    {
        _rules = rules ?? SwipeRules.Default;
        _ticksPerSecond = ticksPerSecond ?? Stopwatch.Frequency;
    }

    /// <summary>Undecided until the drag goes far enough; then fixed for the rest of the swipe.</summary>
    public SwipeAxis Axis { get; private set; }

    /// <summary>The last total reported while the finger moved.</summary>
    public double X => _x;

    /// <summary>The last total reported while the finger moved.</summary>
    public double Y => _y;

    /// <summary>Valid after a <see cref="SwipeStep.Released"/> step.</summary>
    public SwipeRelease Release { get; private set; }

    /// <summary>Feeds one pan event; <paramref name="ticks"/> is the event time (Stopwatch ticks).</summary>
    public SwipeStep Update(PanPhase phase, double totalX, double totalY, long ticks)
    {
        switch (phase)
        {
            case PanPhase.Started:
                Reset();
                return SwipeStep.Started;

            case PanPhase.Running:
                _x = totalX;
                _y = totalY;
                _trackX.Add(totalX, ticks);
                _trackY.Add(totalY, ticks);
                if (Axis == SwipeAxis.Undecided)
                    Axis = _rules.DecideAxis(totalX, totalY);

                return SwipeStep.Moved;

            case PanPhase.Completed:
                // Android may report 0 totals on Completed, so the last running values count too.
                var x = Math.Abs(totalX) >= Math.Abs(_x) ? totalX : _x;
                var y = Math.Abs(totalY) >= Math.Abs(_y) ? totalY : _y;
                Release = new SwipeRelease(x, y, _trackX.Velocity(ticks, _ticksPerSecond), _trackY.Velocity(ticks, _ticksPerSecond));
                return SwipeStep.Released;

            default:
                Release = default;
                return SwipeStep.Canceled;
        }
    }

    /// <summary>True once, as the drag reaches the point where releasing will count, and again if it is dragged back across and out again.</summary>
    public bool Cross(bool reached)
    {
        var rising = reached && !_crossed;
        _crossed = reached;
        return rising;
    }

    /// <summary>Re-arms the tick, for a drag that is not a pan (the queue sheet) but shares the haptic.</summary>
    public void ResetCross() => _crossed = false;

    private void Reset()
    {
        Axis = SwipeAxis.Undecided;
        _x = 0;
        _y = 0;
        _crossed = false;
        _trackX.Reset();
        _trackY.Reset();
        Release = default;
    }
}
