using Microsoft.Maui.Layouts;
using MyToolkit.Theme;

namespace MyToolkit.Controls;

/// <summary>One row of fixed-width tiles: as many as fit the width are shown, the rest collapse to nothing. No scrolling, no stretching.</summary>
public class FitRowLayout : Layout
{
    public static readonly BindableProperty TileWidthProperty = BindableProperty.Create(nameof(TileWidth), typeof(double), typeof(FitRowLayout), 100d, propertyChanged: OnMetricChanged);

    public static readonly BindableProperty SpacingProperty = BindableProperty.Create(nameof(Spacing), typeof(double), typeof(FitRowLayout), 12d, propertyChanged: OnMetricChanged);

    /// <summary>When the row is full, the leftover width goes between the tiles, so the row ends flush with the edge instead of leaving a gap.</summary>
    public static readonly BindableProperty SpreadWhenFullProperty = BindableProperty.Create(nameof(SpreadWhenFull), typeof(bool), typeof(FitRowLayout), false, propertyChanged: OnMetricChanged);

    public bool SpreadWhenFull
    {
        get => (bool)GetValue(SpreadWhenFullProperty);
        set => SetValue(SpreadWhenFullProperty, value);
    }

    public double TileWidth
    {
        get => (double)GetValue(TileWidthProperty);
        set => SetValue(TileWidthProperty, value);
    }

    public double Spacing
    {
        get => (double)GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    protected override ILayoutManager CreateLayoutManager() => new FitRowLayoutManager(this);

    private static void OnMetricChanged(BindableObject bindable, object oldValue, object newValue) => ((FitRowLayout)bindable).InvalidateMeasure();
}

internal sealed class FitRowLayoutManager : LayoutManager
{
    private const double ParkedX = 100000;

    private readonly FitRowLayout _layout;

    public FitRowLayoutManager(FitRowLayout layout) : base(layout) => _layout = layout;

    public override Size Measure(double widthConstraint, double heightConstraint)
    {
        var shown = Math.Min(_layout.Count, Breakpoints.Columns(widthConstraint, _layout.TileWidth, _layout.Spacing));
        var height = 0d;
        for (var i = 0; i < shown; i++)
            height = Math.Max(height, _layout[i].Measure(_layout.TileWidth, double.PositiveInfinity).Height);

        var width = shown == 0 ? 0 : (shown * _layout.TileWidth) + ((shown - 1) * _layout.Spacing);
        return new Size(width, height);
    }

    public override Size ArrangeChildren(Rect bounds)
    {
        var columns = Breakpoints.Columns(bounds.Width, _layout.TileWidth, _layout.Spacing);
        var shown = Math.Min(_layout.Count, columns);
        var gap = _layout.SpreadWhenFull && shown > 1 && _layout.Count >= columns ? Math.Max(_layout.Spacing, (bounds.Width - (shown * _layout.TileWidth)) / (shown - 1)) : _layout.Spacing;
        var x = bounds.X;
        for (var i = 0; i < _layout.Count; i++)
        {
            var child = _layout[i];
            if (i >= shown)
            {
                // A tile that does not fit keeps a normal size and waits far off screen: a rounded clip on a 0 x 0 element is the kind of degenerate geometry the native renderer should never be given.
                var size = child.Measure(_layout.TileWidth, double.PositiveInfinity);
                if (child is VisualElement { InputTransparent: false } parked)
                    parked.InputTransparent = true;

                child.Arrange(new Rect(ParkedX, bounds.Y, _layout.TileWidth, Math.Max(1, size.Height)));
                continue;
            }

            if (child is VisualElement { InputTransparent: true } back)
                back.InputTransparent = false;

            child.Arrange(new Rect(x, bounds.Y, _layout.TileWidth, Math.Max(1, child.DesiredSize.Height)));
            x += _layout.TileWidth + gap;
        }

        return new Size(bounds.Width, bounds.Height);
    }
}
