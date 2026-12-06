namespace MyToolkit.Controls;

/// <summary>Small vertical ticks laid over a seek bar, a progress bar or any track, one per mark (a bookmark, a chapter, a cue point). It takes no touches, so it sits on top of the control it decorates.</summary>
/// <remarks>Drawing follows <see cref="MarkLayout"/>. It redraws when the size or a property changes and holds no event subscriptions.</remarks>
public sealed class MarkTrack : AbsoluteLayout
{
    private const double DefaultMarkWidth = 3;
    private const double DefaultMarkHeight = 10;
    private const double MergeBelow = 6;

    /// <summary>The value at the end of the track, in the unit of <see cref="Marks"/>.</summary>
    public static readonly BindableProperty MaximumProperty = BindableProperty.Create(nameof(Maximum), typeof(double), typeof(MarkTrack), 0d, propertyChanged: (b, _, _) => ((MarkTrack)b).Rebuild());

    /// <summary>Where the marks are, in the unit of <see cref="Maximum"/>.</summary>
    public static readonly BindableProperty MarksProperty = BindableProperty.Create(nameof(Marks), typeof(IReadOnlyList<double>), typeof(MarkTrack), null, propertyChanged: (b, _, _) => ((MarkTrack)b).Rebuild());

    public static readonly BindableProperty MarkColorProperty = BindableProperty.Create(nameof(MarkColor), typeof(Color), typeof(MarkTrack), Colors.Orange, propertyChanged: (b, _, _) => ((MarkTrack)b).Rebuild());

    public static readonly BindableProperty MarkWidthProperty = BindableProperty.Create(nameof(MarkWidth), typeof(double), typeof(MarkTrack), DefaultMarkWidth, propertyChanged: (b, _, _) => ((MarkTrack)b).Rebuild());

    public static readonly BindableProperty MarkHeightProperty = BindableProperty.Create(nameof(MarkHeight), typeof(double), typeof(MarkTrack), DefaultMarkHeight, propertyChanged: (b, _, v) => ((MarkTrack)b).OnMarkHeightChanged((double)v));

    /// <summary>How many marks are drawn at most (the earliest ones), so a huge list stays cheap.</summary>
    public static readonly BindableProperty MaxMarksProperty = BindableProperty.Create(nameof(MaxMarks), typeof(int), typeof(MarkTrack), 60, propertyChanged: (b, _, _) => ((MarkTrack)b).Rebuild());

    public MarkTrack()
    {
        InputTransparent = true;
        HeightRequest = DefaultMarkHeight;
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public IReadOnlyList<double>? Marks
    {
        get => (IReadOnlyList<double>?)GetValue(MarksProperty);
        set => SetValue(MarksProperty, value);
    }

    public Color MarkColor
    {
        get => (Color)GetValue(MarkColorProperty);
        set => SetValue(MarkColorProperty, value);
    }

    public double MarkWidth
    {
        get => (double)GetValue(MarkWidthProperty);
        set => SetValue(MarkWidthProperty, value);
    }

    public double MarkHeight
    {
        get => (double)GetValue(MarkHeightProperty);
        set => SetValue(MarkHeightProperty, value);
    }

    public int MaxMarks
    {
        get => (int)GetValue(MaxMarksProperty);
        set => SetValue(MaxMarksProperty, value);
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        Rebuild();
    }

    private void OnMarkHeightChanged(double height)
    {
        HeightRequest = height;
        Rebuild();
    }

    private void Rebuild()
    {
        Children.Clear();
        if (Marks is not { Count: > 0 } marks)
            return;

        foreach (var x in MarkLayout.Positions(marks, Maximum, Width, MarkWidth, MergeBelow, MaxMarks))
        {
            var mark = new BoxView { Color = MarkColor, CornerRadius = MarkWidth / 2, WidthRequest = MarkWidth, HeightRequest = MarkHeight, InputTransparent = true };
            Children.Add(mark);
            SetLayoutBounds((IView)mark, new Rect(x, 0, MarkWidth, MarkHeight));
        }
    }
}
