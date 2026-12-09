using System.Windows.Input;
using MyToolkit.Theme;

namespace MyToolkit.Controls;

/// <summary>How a detail page opens. Pick per page with <see cref="DetailHeader.HeaderStyle"/> (and the same value on <see cref="DetailTopBar"/>).</summary>
public enum DetailHeaderStyle
{
    /// <summary>A: full-width cover fading into the page, title over its bottom edge; only the back button floats on top.</summary>
    Hero,

    /// <summary>B: like <see cref="Hero"/>, and a slim bar with the small title fades in once the hero has scrolled away.</summary>
    CollapsingHero,

    /// <summary>C: no picture, a big title under the back button that shrinks into the slim bar on scroll. For settings-like pages.</summary>
    LargeTitle,

    /// <summary>D: like <see cref="CollapsingHero"/> but the hero is a palette gradient with a big glyph. For things with no cover (playlists, folders).</summary>
    PaletteHero,
}

/// <summary>How the cover sits in the hero. Set per page with <see cref="DetailHeader.CoverFit"/>.</summary>
public enum DetailCoverFit
{
    /// <summary>Full width, cropped to fill the hero (the default). Soft on a very wide window, but the most immersive.</summary>
    Fill,

    /// <summary>A centred square the height of the hero, the rest stays the page colour. Sharp on tablets and desktops.</summary>
    Square,

    /// <summary>The whole cover, uncropped, centred in the hero.</summary>
    Fit,
}

/// <summary>The top block of a detail page, meant as a list header: hero (picture or palette), title, subtitle, caption, and a footer slot for an action row.</summary>
/// <remarks>Everything is a transform or a colour, so scrolling costs no layout work. Colours come from <see cref="ThemeColors"/> tokens (Surface, SurfaceContainer, OnSurface, OnSurfaceVariant, Primary, PrimaryContainer); the theme subscription lives only while the control has a handler.</remarks>
public partial class DetailHeader : ContentView
{
    public static readonly BindableProperty HeaderStyleProperty = BindableProperty.Create(nameof(HeaderStyle), typeof(DetailHeaderStyle), typeof(DetailHeader), DetailHeaderStyle.CollapsingHero, propertyChanged: Refresh);

    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(DetailHeader), string.Empty, propertyChanged: Refresh);

    public static readonly BindableProperty SubtitleProperty = BindableProperty.Create(nameof(Subtitle), typeof(string), typeof(DetailHeader), string.Empty, propertyChanged: Refresh);

    public static readonly BindableProperty CaptionProperty = BindableProperty.Create(nameof(Caption), typeof(string), typeof(DetailHeader), string.Empty, propertyChanged: Refresh);

    public static readonly BindableProperty CoverProperty = BindableProperty.Create(nameof(Cover), typeof(ImageSource), typeof(DetailHeader), null, propertyChanged: Refresh);

    public static readonly BindableProperty CoverFitProperty = BindableProperty.Create(nameof(CoverFit), typeof(DetailCoverFit), typeof(DetailHeader), DetailCoverFit.Fill, propertyChanged: Refresh);

    public static readonly BindableProperty PlaceholderGlyphProperty = BindableProperty.Create(nameof(PlaceholderGlyph), typeof(string), typeof(DetailHeader), string.Empty, propertyChanged: Refresh);

    public static readonly BindableProperty SubtitleCommandProperty = BindableProperty.Create(nameof(SubtitleCommand), typeof(ICommand), typeof(DetailHeader), null, propertyChanged: Refresh);

    public static readonly BindableProperty FooterProperty = BindableProperty.Create(nameof(Footer), typeof(View), typeof(DetailHeader), null, propertyChanged: (b, _, v) => ((DetailHeader)b).OnFooterChanged((View?)v));

    /// <summary>A small label over the title, shown only inline (a pane), e.g. "Playlist".</summary>
    public static readonly BindableProperty KickerProperty = BindableProperty.Create(nameof(Kicker), typeof(string), typeof(DetailHeader), string.Empty, propertyChanged: Refresh);

    public static readonly BindableProperty HeroHeightProperty = BindableProperty.Create(nameof(HeroHeight), typeof(double), typeof(DetailHeader), 300d, propertyChanged: Refresh);

    /// <summary>True inside a master-detail pane (set by <see cref="InlinePanes"/>): the cover is a rounded square beside the text on a tinted band, not a full-width hero. Ignored for <see cref="DetailHeaderStyle.LargeTitle"/>.</summary>
    public static readonly BindableProperty IsInlineProperty = BindableProperty.Create(nameof(IsInline), typeof(bool), typeof(DetailHeader), false, propertyChanged: Refresh);

    private const double InlineCover = 160;

    private TapGestureRecognizer? _subtitleTap;

    public DetailHeader()
    {
        InitializeComponent();
        Apply();
    }

    public DetailHeaderStyle HeaderStyle
    {
        get => (DetailHeaderStyle)GetValue(HeaderStyleProperty);
        set => SetValue(HeaderStyleProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Secondary line, drawn as a link in the primary colour when <see cref="SubtitleCommand"/> is set (the tap area is the text only).</summary>
    public string Kicker
    {
        get => (string)GetValue(KickerProperty);
        set => SetValue(KickerProperty, value);
    }

    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public string Caption
    {
        get => (string)GetValue(CaptionProperty);
        set => SetValue(CaptionProperty, value);
    }

    /// <summary>The picture for the hero (a URL string also works from XAML); none shows the placeholder glyph.</summary>
    public ImageSource? Cover
    {
        get => (ImageSource?)GetValue(CoverProperty);
        set => SetValue(CoverProperty, value);
    }

    public DetailCoverFit CoverFit
    {
        get => (DetailCoverFit)GetValue(CoverFitProperty);
        set => SetValue(CoverFitProperty, value);
    }

    /// <summary>Material glyph shown big while there is no picture (and always for <see cref="DetailHeaderStyle.PaletteHero"/>).</summary>
    public string PlaceholderGlyph
    {
        get => (string)GetValue(PlaceholderGlyphProperty);
        set => SetValue(PlaceholderGlyphProperty, value);
    }

    public ICommand? SubtitleCommand
    {
        get => (ICommand?)GetValue(SubtitleCommandProperty);
        set => SetValue(SubtitleCommandProperty, value);
    }

    /// <summary>Content under the title, usually the page's action row.</summary>
    public View? Footer
    {
        get => (View?)GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    public bool IsInline
    {
        get => (bool)GetValue(IsInlineProperty);
        set => SetValue(IsInlineProperty, value);
    }

    public double HeroHeight
    {
        get => (double)GetValue(HeroHeightProperty);
        set => SetValue(HeroHeightProperty, value);
    }

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);
        if (args.OldHandler is not null && Application.Current is { } app)
            app.RequestedThemeChanged -= OnThemeChanged;

        if (args.NewHandler is not null && Application.Current is { } current)
        {
            current.RequestedThemeChanged += OnThemeChanged;
            Apply();
        }
    }

    private void OnFooterChanged(View? footer)
    {
        FooterHost.Content = footer;
        PropagateInline(footer, IsInline && HeaderStyle != DetailHeaderStyle.LargeTitle);
    }

    // Tells every IInlineAware view in the footer (the action row, however deep) which layout is showing.
    private static void PropagateInline(IVisualTreeElement? element, bool inline)
    {
        if (element is null)
            return;

        if (element is IInlineAware aware)
            aware.IsInline = inline;

        foreach (var child in element.GetVisualChildren())
            PropagateInline(child, inline);
    }

    private void OnThemeChanged(object? sender, AppThemeChangedEventArgs e) => Apply();

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        ApplyCoverFit(width);
    }

    private void ApplyCoverFit(double width)
    {
        // Square never exceeds the available width, so it is full-bleed on a narrow phone anyway.
        var fit = IsInline ? DetailCoverFit.Fill : CoverFit;
        var square = fit == DetailCoverFit.Square && width > 0 ? Math.Min(HeroHeight, width) : -1;
        var aspect = fit == DetailCoverFit.Fit ? Aspect.AspectFit : Aspect.AspectFill;
        var centered = fit != DetailCoverFit.Fill;
        if (Math.Abs(HeroImage.WidthRequest - square) < 0.5 && HeroImage.Aspect == aspect)
            return;

        HeroImage.WidthRequest = square;
        HeroImage.Aspect = aspect;
        HeroImage.HorizontalOptions = centered ? LayoutOptions.Center : LayoutOptions.Fill;
    }

    private static void Refresh(BindableObject bindable, object oldValue, object newValue) => ((DetailHeader)bindable).Apply();

    private void Apply()
    {
        var style = HeaderStyle;
        var hero = style != DetailHeaderStyle.LargeTitle;
        var palette = style == DetailHeaderStyle.PaletteHero;
        var hasImage = !palette && Cover is not null;
        var inline = IsInline && hero;

        HeroGrid.IsVisible = hero;
        HeroGrid.HeightRequest = inline ? InlineCover : HeroHeight;
        HeroGrid.WidthRequest = inline ? InlineCover : -1;
        CoverFrame.HorizontalOptions = inline ? LayoutOptions.Start : LayoutOptions.Fill;
        CoverShape.CornerRadius = inline ? 16 : 0;
        // Columns: a start gutter (room for the pane's floating back arrow), the cover, the text.
        Top.ColumnDefinitions[0].Width = inline ? 12 : 0;
        Grid.SetColumn(CoverFrame, inline ? 1 : 0);
        Grid.SetColumnSpan(CoverFrame, inline ? 1 : 3);
        Grid.SetColumn(TextBlock, inline ? 2 : 0);
        Grid.SetColumnSpan(TextBlock, inline ? 1 : 3);

        // Symmetric paddings keep the row right-to-left safe.
        // Inline the tinted band runs edge to edge across the pane.
        Root.Margin = inline ? new Thickness(0, 0, 0, 8) : Thickness.Zero;
        Top.Padding = inline ? new Thickness(20, 20, 20, 24) : Thickness.Zero;
        Top.ColumnSpacing = inline ? 20 : 0;
        Grid.SetRowSpan(CoverFrame, inline ? 2 : 1);
        Grid.SetColumn(FooterHost, inline ? 2 : 0);
        Grid.SetColumnSpan(FooterHost, inline ? 1 : 3);
        FooterHost.Padding = inline ? new Thickness(0, 8, 0, 0) : new Thickness(16, 0, 16, 8);
        PropagateInline(FooterHost.Content, inline);
        TintFill.IsVisible = inline;
        ThemeColors.Set(TintFill, BackgroundColorProperty, "SurfaceContainerHigh");
        HeroImage.IsVisible = hasImage;
        HeroImage.Source = hasImage ? Cover : null;
        ApplyCoverFit(Width);
        GlyphLabel.Text = PlaceholderGlyph;
        GlyphLabel.FontSize = inline ? 56 : 96;
        GlyphLabel.IsVisible = hero && !hasImage && !string.IsNullOrEmpty(PlaceholderGlyph);
        HeroFade.IsVisible = hero && !palette && !inline;

        // The gradient fades the hero into the page; a small cover beside the text stays a flat tile instead.
        if (palette && !inline)
        {
            HeroFill.Background = PaletteGradient();
        }
        else
        {
            HeroFill.Background = null;
            ThemeColors.Set(HeroFill, BackgroundColorProperty, palette ? "SecondaryContainer" : "SurfaceContainerHigh");
        }

        ThemeColors.Set(GlyphLabel, Label.TextColorProperty, palette ? "OnPrimaryContainer" : "OnSurfaceVariant");
        GlyphLabel.Opacity = palette && !inline ? 0.55 : 1;

        TextBlock.VerticalOptions = hero ? LayoutOptions.End : LayoutOptions.Start;
        TextBlock.Padding = inline ? Thickness.Zero : hero ? new Thickness(20, 0, 20, 12) : new Thickness(20, 72, 20, 12);
        TitleLabel.FontSize = style == DetailHeaderStyle.LargeTitle ? 34 : inline ? 22 : 30;
        TitleLabel.MaxLines = inline ? 1 : 2;
        KickerLabel.Text = Kicker;
        KickerLabel.IsVisible = inline && !string.IsNullOrEmpty(Kicker);
        ThemeColors.Set(KickerLabel, Label.TextColorProperty, "OnSurfaceVariant");
        TitleLabel.Text = Title;
        ThemeColors.Set(TitleLabel, Label.TextColorProperty, "OnSurface");

        SubtitleLabel.Text = Subtitle;
        SubtitleLabel.IsVisible = !string.IsNullOrEmpty(Subtitle);
        ThemeColors.Set(SubtitleLabel, Label.TextColorProperty, SubtitleCommand is null ? "OnSurfaceVariant" : "Primary");
        SetSubtitleTap();

        CaptionLabel.Text = Caption;
        CaptionLabel.IsVisible = !string.IsNullOrEmpty(Caption);
        ThemeColors.Set(CaptionLabel, Label.TextColorProperty, "OnSurfaceVariant");
    }

    private void SetSubtitleTap()
    {
        if (_subtitleTap is not null)
        {
            SubtitleLabel.GestureRecognizers.Remove(_subtitleTap);
            _subtitleTap = null;
        }

        if (SubtitleCommand is null)
            return;

        _subtitleTap = new TapGestureRecognizer { Command = SubtitleCommand };
        SubtitleLabel.GestureRecognizers.Add(_subtitleTap);
    }

    // Primary container at the top easing into the page colour, so each palette gives its own mood.
    private static LinearGradientBrush? PaletteGradient()
    {
        if (ThemeColors.Current("PrimaryContainer") is not { } top || ThemeColors.Current("SurfaceContainer") is not { } bottom)
            return null;

        return new LinearGradientBrush([new GradientStop(top, 0), new GradientStop(bottom, 1)], new Point(0, 0), new Point(0, 1));
    }
}
