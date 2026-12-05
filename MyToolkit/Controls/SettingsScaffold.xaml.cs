using MyToolkit.Services.Navigation;
using MyToolkit.Theme;

namespace MyToolkit.Controls;

/// <summary>The frame of a settings page: back arrow, title, scrolling body (what is put inside the tag) and a busy scrim. Bind <see cref="IsBusy"/> to the view-model's.</summary>
[ContentProperty(nameof(Body))]
public partial class SettingsScaffold : ContentView
{
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(SettingsScaffold), string.Empty);

    public static readonly BindableProperty IsBusyProperty = BindableProperty.Create(nameof(IsBusy), typeof(bool), typeof(SettingsScaffold), false);

    /// <summary>True (the default): the body scrolls inside the frame. False: the body fills the frame and scrolls its own parts.</summary>
    public static readonly BindableProperty ScrollsProperty = BindableProperty.Create(nameof(Scrolls), typeof(bool), typeof(SettingsScaffold), true, propertyChanged: (b, _, _) => ((SettingsScaffold)b).Place());

    private View? _body;

    public SettingsScaffold()
    {
        InitializeComponent();
        BackButton.Glyph = Direction.BackArrow;
        ThemeColors.Set(BackButton, IconButton.GlyphColorProperty, "OnSurface");
        ThemeColors.Set(TitleLabel, Label.TextColorProperty, "OnSurface");
        ThemeColors.Set(Spinner, ActivityIndicator.ColorProperty, "Primary");
    }

    public bool Scrolls
    {
        get => (bool)GetValue(ScrollsProperty);
        set => SetValue(ScrollsProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public bool IsBusy
    {
        get => (bool)GetValue(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    /// <summary>What the page puts inside the tag: its sections and cards.</summary>
    public View? Body
    {
        get => _body;
        set
        {
            _body = value;
            Place();
        }
    }

    // One view can have one parent: it is lifted out of the host it was in before it goes into the other.
    private void Place()
    {
        BodyHost.Content = null;
        FixedHost.Content = null;
        BodyScroll.IsVisible = Scrolls;
        FixedHost.IsVisible = !Scrolls;
        (Scrolls ? BodyHost : FixedHost).Content = _body;
    }

    private async void OnBackTapped(object? sender, EventArgs e) => await Navigator.PopAsync();
}
