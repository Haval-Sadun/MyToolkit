namespace MyToolkit.Controls;

/// <summary>Small determinate progress ring (track circle + rounded arc from 12 o'clock, clockwise) — MAUI only ships a linear ProgressBar.</summary>
/// <remarks>Generic, no app types.</remarks>
public sealed class ProgressRing : GraphicsView, IDrawable
{
    public static readonly BindableProperty ProgressProperty = BindableProperty.Create(nameof(Progress), typeof(double), typeof(ProgressRing), 0d, propertyChanged: Redraw);

    public static readonly BindableProperty RingColorProperty = BindableProperty.Create(nameof(RingColor), typeof(Color), typeof(ProgressRing), Colors.Gray, propertyChanged: Redraw);

    public static readonly BindableProperty TrackColorProperty = BindableProperty.Create(nameof(TrackColor), typeof(Color), typeof(ProgressRing), Colors.LightGray, propertyChanged: Redraw);

    public static readonly BindableProperty ThicknessProperty = BindableProperty.Create(nameof(Thickness), typeof(float), typeof(ProgressRing), 2.5f, propertyChanged: Redraw);

    public ProgressRing()
    {
        Drawable = this;
        BackgroundColor = Colors.Transparent;
    }

    /// <summary>0 to 1.</summary>
    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public Color RingColor
    {
        get => (Color)GetValue(RingColorProperty);
        set => SetValue(RingColorProperty, value);
    }

    public Color TrackColor
    {
        get => (Color)GetValue(TrackColorProperty);
        set => SetValue(TrackColorProperty, value);
    }

    public float Thickness
    {
        get => (float)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var diameter = Math.Min(dirtyRect.Width, dirtyRect.Height) - Thickness;
        if (diameter <= 0)
            return;

        var x = dirtyRect.Center.X - (diameter / 2);
        var y = dirtyRect.Center.Y - (diameter / 2);

        canvas.StrokeSize = Thickness;
        canvas.StrokeColor = TrackColor;
        canvas.DrawEllipse(x, y, diameter, diameter);

        var progress = Math.Clamp(Progress, 0, 1);
        if (progress <= 0)
            return;

        canvas.StrokeColor = RingColor;
        canvas.StrokeLineCap = LineCap.Round;
        if (progress >= 1)
        {
            canvas.DrawEllipse(x, y, diameter, diameter);
            return;
        }

        // MAUI Graphics angles: 0° at 3 o'clock, counter-clockwise positive — start at 12 (90°), sweep clockwise.
        var sweep = (float)(360 * progress);
        canvas.DrawArc(x, y, diameter, diameter, 90, 90 - sweep, clockwise: true, closed: false);
    }

    private static void Redraw(BindableObject bindable, object oldValue, object newValue) => ((ProgressRing)bindable).Invalidate();
}
