using System.Diagnostics;
using MyToolkit.Services;

namespace MyToolkit.Gestures;

/// <summary>Connects <see cref="SwipeGesture"/> to MAUI's pan gesture and haptics.</summary>
public static class SwipeGestureExtensions
{
    /// <summary>Feeds a <see cref="PanGestureRecognizer"/> event to the gesture, stamped now.</summary>
    public static SwipeStep Update(this SwipeGesture gesture, PanUpdatedEventArgs e) => gesture.Update(ToPhase(e.StatusType), e.TotalX, e.TotalY, Stopwatch.GetTimestamp());

    /// <summary>One light tick as the drag reaches the point where releasing will count.</summary>
    public static void TickWhenCrossed(this SwipeGesture gesture, bool reached)
    {
        if (gesture.Cross(reached))
            Haptics.Click();
    }

    private static PanPhase ToPhase(GestureStatus status) => status switch
    {
        GestureStatus.Started => PanPhase.Started,
        GestureStatus.Running => PanPhase.Running,
        GestureStatus.Completed => PanPhase.Completed,
        _ => PanPhase.Canceled,
    };
}
