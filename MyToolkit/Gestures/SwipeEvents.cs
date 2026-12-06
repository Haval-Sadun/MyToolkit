namespace MyToolkit.Gestures;

/// <summary>How a sideways swipe ended.</summary>
public enum SwipeOutcome
{
    Ignored,
    Next,
    Previous,
    Cancelled,
    NoMore,
    Dismissed,
}

public static class SwipeOutcomeNames
{
    /// <summary>The snake_case name used in log lines.</summary>
    public static string LogName(this SwipeOutcome outcome) => outcome switch
    {
        SwipeOutcome.Next => "next",
        SwipeOutcome.Previous => "previous",
        SwipeOutcome.Cancelled => "cancelled",
        SwipeOutcome.NoMore => "no_more",
        SwipeOutcome.Dismissed => "dismissed",
        _ => "ignored",
    };
}

/// <summary>Raised when a pan begins; set <see cref="Cancel"/> to ignore the whole gesture (the screen is busy with something else).</summary>
public sealed class SwipeStartingEventArgs : EventArgs
{
    public bool Cancel { get; set; }
}

/// <summary>A vertical drag handed to the screen: where the finger is (X, Y), the speed along Y at release, and whether the platform cancelled it.</summary>
public readonly record struct SwipeVerticalEventArgs(double X, double Y, double Velocity, bool Cancelled);

/// <summary>A sideways or undecided gesture that has finished and settled.</summary>
public readonly record struct SwipeFinishedEventArgs(SwipeAxis Axis, SwipeOutcome Outcome, double X, double Y);
