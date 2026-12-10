namespace MyToolkit.Services.Popups;

/// <summary>Wraps anything that can be dragged down to dismiss (a sheet's content, a list in a sheet). On Android its native view takes a downward drag before any child (row, list) can keep it; elsewhere it is a plain ContentView.</summary>
public sealed class SheetSurface : ContentView
{
    /// <summary>Asked when a downward drag starts: false while the body is scrolled off its top.</summary>
    public Func<bool>? CanDrag { get; set; }

    public Action<double>? Dragged { get; set; }

    /// <summary>Distance and downward speed (dp and dp/s) at release; cancelled when the touch was taken away.</summary>
    public Action<double, double, bool>? Released { get; set; }
}
