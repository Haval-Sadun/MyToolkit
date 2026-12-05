using MyToolkit.Theme;

namespace MyToolkit.Controls;

/// <summary>How far through something, 0 to 1: a rounded track filled in the primary colour up to that point, with the percentage beside it.</summary>
/// <remarks>Colours come from the OutlineVariant and Primary <see cref="ThemeColors"/> tokens.</remarks>
public partial class PercentBar : ContentView
{
    public static readonly BindableProperty FractionProperty = BindableProperty.Create(nameof(Fraction), typeof(double), typeof(PercentBar), 0d, propertyChanged: (b, _, _) => ((PercentBar)b).Apply());

    /// <summary>Whether the percentage is written beside the bar.</summary>
    public static readonly BindableProperty ShowPercentProperty = BindableProperty.Create(nameof(ShowPercent), typeof(bool), typeof(PercentBar), true, propertyChanged: (b, _, _) => ((PercentBar)b).Apply());

    public PercentBar()
    {
        InitializeComponent();
        ThemeColors.Set(Track, BackgroundColorProperty, "OutlineVariant");
        ThemeColors.Set(Fill, BackgroundColorProperty, "Primary");
        ThemeColors.Set(Percent, Label.TextColorProperty, "Primary");
        Apply();
    }

    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    public bool ShowPercent
    {
        get => (bool)GetValue(ShowPercentProperty);
        set => SetValue(ShowPercentProperty, value);
    }

    private void Apply()
    {
        var fraction = Math.Clamp(double.IsNaN(Fraction) ? 0 : Fraction, 0, 1);

        // The fill is a star-sized share of the track: no width to measure.
        Bar.ColumnDefinitions =
        [
            new ColumnDefinition(new GridLength(Math.Max(fraction, 0.0001), GridUnitType.Star)),
            new ColumnDefinition(new GridLength(Math.Max(1 - fraction, 0.0001), GridUnitType.Star)),
        ];
        Grid.SetColumn(Fill, 0);
        Grid.SetColumnSpan(Track, 2);
        Fill.IsVisible = fraction > 0;
        Percent.IsVisible = ShowPercent;
        Percent.Text = $"{(int)Math.Round(fraction * 100)}%";
    }
}
