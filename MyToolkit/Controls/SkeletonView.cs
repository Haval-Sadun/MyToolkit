using MyToolkit.Theme;

namespace MyToolkit.Controls;

/// <summary>What a skeleton imitates.</summary>
public enum SkeletonKind
{
    /// <summary>One row of cover tiles (a shelf, a grid): as many as fit, never more than <see cref="SkeletonView.Count"/>.</summary>
    Tiles,

    /// <summary>A list of rows: a small square and two lines.</summary>
    Rows,
}

/// <summary>A flat placeholder shown while a screen or a list loads: grey blocks shaped like the content, no images, no animation. Put it where the content goes and bind <c>IsVisible</c> to the loading flag.</summary>
/// <remarks>Input-transparent, so it never swallows a tap.</remarks>
public sealed class SkeletonView : ContentView
{
    public static readonly BindableProperty KindProperty = BindableProperty.Create(nameof(Kind), typeof(SkeletonKind), typeof(SkeletonView), SkeletonKind.Tiles, propertyChanged: (b, _, _) => ((SkeletonView)b).Rebuild());

    public static readonly BindableProperty CountProperty = BindableProperty.Create(nameof(Count), typeof(int), typeof(SkeletonView), 6, propertyChanged: (b, _, _) => ((SkeletonView)b).Rebuild());

    public static readonly BindableProperty TileWidthProperty = BindableProperty.Create(nameof(TileWidth), typeof(double), typeof(SkeletonView), 150d, propertyChanged: (b, _, _) => ((SkeletonView)b).Rebuild());

    public static readonly BindableProperty SpacingProperty = BindableProperty.Create(nameof(Spacing), typeof(double), typeof(SkeletonView), 12d, propertyChanged: (b, _, _) => ((SkeletonView)b).Rebuild());

    public SkeletonView()
    {
        InputTransparent = true;
        Rebuild();
    }

    public SkeletonKind Kind
    {
        get => (SkeletonKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    /// <summary>The most blocks built (tiles) or the rows (list).</summary>
    public int Count
    {
        get => (int)GetValue(CountProperty);
        set => SetValue(CountProperty, value);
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

    private void Rebuild() => Content = Kind == SkeletonKind.Tiles ? BuildTiles() : BuildRows();

    private View BuildTiles()
    {
        var row = new FitRowLayout { TileWidth = TileWidth, Spacing = Spacing, SpreadWhenFull = true };
        for (var i = 0; i < Count; i++)
        {
            var tile = new VerticalStackLayout { Spacing = 6 };
            tile.Add(Block(TileWidth, TileWidth, 14));
            tile.Add(Block(TileWidth * 0.8, 12, 4));
            tile.Add(Block(TileWidth * 0.5, 10, 4));
            row.Add(tile);
        }

        return row;
    }

    private View BuildRows()
    {
        var list = new VerticalStackLayout { Spacing = 12 };
        for (var i = 0; i < Count; i++)
        {
            var line = new Grid { ColumnDefinitions = [new ColumnDefinition(56), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 14 };
            line.Add(Block(56, 56, 10));
            var text = new VerticalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center };
            text.Add(new BoxView().Flat(220, 14));
            text.Add(new BoxView().Flat(140, 12));
            line.Add(text, 1);
            list.Add(line);
        }

        return list;
    }

    private static Border Block(double width, double height, double corner)
    {
        var block = new Border { WidthRequest = width, HeightRequest = height, StrokeThickness = 0, HorizontalOptions = LayoutOptions.Start, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = corner } };
        ThemeColors.Set(block, VisualElement.BackgroundColorProperty, "SurfaceContainerHigh");
        return block;
    }
}

internal static class SkeletonBoxExtensions
{
    public static BoxView Flat(this BoxView bar, double width, double height)
    {
        bar.WidthRequest = width;
        bar.HeightRequest = height;
        bar.CornerRadius = 4;
        bar.HorizontalOptions = LayoutOptions.Start;
        ThemeColors.Set(bar, BoxView.ColorProperty, "SurfaceContainerHigh");
        return bar;
    }
}

