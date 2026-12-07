using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyToolkit.Theme;

namespace MyToolkit.Appearance;

/// <summary>A theme as the preview paints it: the app's own colours for the mode in use, so the mock shows what will really be there after a restart.</summary>
public sealed class PalettePreview
{
    public PalettePreview(ColorPalette palette, bool dark)
    {
        var mode = dark ? "Dark" : "Light";
        Color Get(string key) => Color.FromArgb(palette.Colors[key + mode]);

        Name = palette.Name;
        Description = palette.Description;
        Page = Get("Surface");
        Container = Get("PrimaryContainer");
        OnContainer = Get("OnPrimaryContainer");
        OnContainerMuted = OnContainer.WithAlpha(0.72f);
        Track = OnContainer.WithAlpha(0.3f);
        Accent = Get("Primary");
        OnAccent = Get("OnPrimary");
    }

    public string Name { get; }

    public string Description { get; }

    /// <summary>The page behind the card.</summary>
    public Color Page { get; }

    public Color Container { get; }

    public Color OnContainer { get; }

    public Color OnContainerMuted { get; }

    /// <summary>The unfilled part of the progress line.</summary>
    public Color Track { get; }

    public Color Accent { get; }

    public Color OnAccent { get; }
}

/// <summary>One round swatch of the theme sheet. Carries its own command so the template binds without reaching up to the sheet's view-model.</summary>
public sealed partial class PaletteSwatch : ObservableObject
{
    public PaletteSwatch(ColorPalette palette, Action<PaletteSwatch> choose)
    {
        Palette = palette;
        Seed = Color.FromArgb(palette.Colors["Seed"]);
        SelectCommand = new RelayCommand(() => choose(this));
    }

    public ColorPalette Palette { get; }

    public string Name => Palette.Name;

    public Color Seed { get; }

    [ObservableProperty]
    private bool _isSelected;

    public ICommand SelectCommand { get; }
}

/// <summary>The color theme sheet: a swatch per theme and one large preview of the chosen one. Choosing only previews; the caller applies it.</summary>
public sealed partial class PaletteSheetViewModel : ObservableObject
{
    private readonly bool _dark = Application.Current?.RequestedTheme == AppTheme.Dark;

    public PaletteSheetViewModel(IReadOnlyList<ColorPalette> palettes, ColorPalette selected)
    {
        Swatches = palettes.Select(palette => new PaletteSwatch(palette, Choose)).ToList();
        Selected = selected;
        _preview = new PalettePreview(selected, _dark);
        foreach (var swatch in Swatches)
            swatch.IsSelected = swatch.Palette == selected;
    }

    public IReadOnlyList<PaletteSwatch> Swatches { get; }

    public ColorPalette Selected { get; private set; }

    [ObservableProperty]
    private PalettePreview _preview;

    private void Choose(PaletteSwatch picked)
    {
        Selected = picked.Palette;
        Preview = new PalettePreview(picked.Palette, _dark);
        foreach (var swatch in Swatches)
            swatch.IsSelected = swatch == picked;
    }
}
