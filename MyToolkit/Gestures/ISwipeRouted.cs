namespace MyToolkit.Gestures;

/// <summary>A control whose sideways drag over a zone is followed from the platform's raw touches, because a scrolling list inside the zone takes the touch before any pan recognizer on a parent hears it.</summary>
internal interface ISwipeRouted
{
    /// <summary>The view whose area starts a drag.</summary>
    View? SwipeZone { get; }

    /// <summary>A sideways drag began: false when the control will not take it now.</summary>
    bool TryBeginDrag();

    /// <summary>The finger is this far (dip) from where the drag began.</summary>
    void DragTo(double dx);

    /// <summary>The finger lifted at this distance (0 when the touch was cancelled).</summary>
    void EndDrag(double dx);
}
