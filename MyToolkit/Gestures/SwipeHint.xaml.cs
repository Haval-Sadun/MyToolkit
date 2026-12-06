using MyToolkit.Theme;

namespace MyToolkit.Gestures;

/// <summary>A glyph that appears at the edge a view is dragged away from, growing and solidifying as the swipe nears its commit point.</summary>
/// <remarks>Colours come from the PrimaryContainer and OnPrimaryContainer <see cref="ThemeColors"/> tokens. The caller gives the physical side; the hint turns it into Start or End by its own flow direction.</remarks>
public partial class SwipeHint : ContentView
{
    /// <summary>A round chip behind the glyph; off for the glyph alone.</summary>
    public static readonly BindableProperty FilledProperty = BindableProperty.Create(nameof(Filled), typeof(bool), typeof(SwipeHint), true, propertyChanged: (b, _, _) => ((SwipeHint)b).ApplyStyle());

    public SwipeHint()
    {
        InitializeComponent();
        ThemeColors.Set(Glyph, Label.TextColorProperty, "OnPrimaryContainer");
        ApplyStyle();
    }

    public bool Filled
    {
        get => (bool)GetValue(FilledProperty);
        set => SetValue(FilledProperty, value);
    }

    /// <summary>Shows <paramref name="glyph"/> on <paramref name="side"/>; a <paramref name="progress"/> of 0 hides it.</summary>
    public void Show(HintSide side, string glyph, double progress)
    {
        if (progress <= 0)
        {
            Hide();
            return;
        }

        // End and Start follow the flow direction; the side asked for is physical.
        var rightToLeft = ((IVisualElementController)this).EffectiveFlowDirection.HasFlag(EffectiveFlowDirection.RightToLeft);
        HorizontalOptions = (side == HintSide.Right) != rightToLeft ? LayoutOptions.End : LayoutOptions.Start;
        Glyph.Text = glyph;
        IsVisible = true;
        Opacity = progress;
        Scale = 0.7 + 0.3 * progress;
    }

    public void Hide() => IsVisible = false;

    private void ApplyStyle()
    {
        if (Filled)
        {
            ThemeColors.Set(Chip, BackgroundColorProperty, "PrimaryContainer");
            Chip.WidthRequest = 48;
            Chip.HeightRequest = 48;
            return;
        }

        Chip.StrokeShape = new Microsoft.Maui.Controls.Shapes.Rectangle();
        Chip.SetAppThemeColor(BackgroundColorProperty, Colors.Transparent, Colors.Transparent);
        Chip.WidthRequest = -1;
        Chip.HeightRequest = -1;
    }
}
