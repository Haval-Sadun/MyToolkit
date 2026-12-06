using Microsoft.Maui.Controls.Shapes;
using MyToolkit.Theme;

namespace MyToolkit.Controls;

/// <summary>The look of a <see cref="Bubble"/>: a rounded card around <see cref="Body"/> with a tail that points at the anchor. Shown by <see cref="Bubble"/>; it can also be placed in a page like any view.</summary>
/// <remarks>Colours come from the Surface, SurfaceContainerHigh and OutlineVariant <see cref="ThemeColors"/> tokens.</remarks>
public partial class BubbleView : ContentView
{
    public const double TailHeight = 10;
    private const double TailWidth = 14;
    private const double TailEdge = 12;

    public static readonly BindableProperty BodyProperty = BindableProperty.Create(nameof(Body), typeof(View), typeof(BubbleView), null, propertyChanged: (b, _, v) => ((BubbleView)b).Card.Content = (View?)v);

    public BubbleView()
    {
        InitializeComponent();
        ThemeColors.Set(Card, BackgroundColorProperty, "SurfaceContainerHigh");
        SetBrush(Card, Border.StrokeProperty, "OutlineVariant");
        SetBrush(Tail, Shape.FillProperty, "SurfaceContainerHigh");
        SetBrush(Tail, Shape.StrokeProperty, "OutlineVariant");
    }

    // Stroke and fill take brushes, which ThemeColors.Set (colours only) cannot follow.
    private static void SetBrush(BindableObject target, BindableProperty property, string token)
    {
        if (ThemeColors.Get($"{token}Light") is { } light && ThemeColors.Get($"{token}Dark") is { } dark)
            target.SetAppTheme<Brush>(property, new SolidColorBrush(light), new SolidColorBrush(dark));
    }

    /// <summary>What the bubble shows.</summary>
    public View? Body
    {
        get => (View?)GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }

    /// <summary>Points the tail at this x, measured from the bubble's left edge.</summary>
    public void PointTailAt(double x, double width) => Tail.Margin = new Thickness(Math.Clamp(x - TailWidth / 2, TailEdge, Math.Max(TailEdge, width - TailWidth - TailEdge)), -1, 0, 0);

    public void HideTail() => Tail.IsVisible = false;
}
