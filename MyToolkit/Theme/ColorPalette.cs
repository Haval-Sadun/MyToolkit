using MyToolkit.Services.Errors;

namespace MyToolkit.Theme;

/// <summary>One selectable colour theme: hex values for every colour key the app's XAML reads, as {Token}Light and {Token}Dark pairs (<see cref="Hosting.ToolkitChecks.RequiredColorTokens"/> minus Error; <c>UseAppearance</c> checks them at startup), plus <c>Seed</c>, the accent shown as its swatch.</summary>
public sealed record ColorPalette(string Id, string Name, string Description, IReadOnlyDictionary<string, string> Colors);

/// <summary>The colour themes an app offers, the saved choice and how a theme is written into the app's colour dictionary. Pages resolve colours once as they load, so a theme applies on the next launch: call <see cref="ApplyTo(ResourceDictionary)"/> from the dictionary that App.xaml merges first.</summary>
/// <param name="preferenceKey">The Preferences key the choice is saved under.</param>
/// <param name="all">The themes, the first the fallback when the saved id no longer exists.</param>
/// <param name="defaultId">The id used until the user picks one.</param>
/// <param name="extras">Colours of the app's own that derive from a theme (a mini-player's muted text): called after the theme's colours are written.</param>
public sealed class ColorPaletteSet(string preferenceKey, IReadOnlyList<ColorPalette> all, string defaultId, Action<ResourceDictionary, ColorPalette>? extras = null)
{
    public string DefaultId => defaultId;

    public IReadOnlyList<ColorPalette> All => all;

    /// <summary>The saved choice, or the default when none is saved (or a saved id no longer exists).</summary>
    public ColorPalette Current => all.FirstOrDefault(palette => palette.Id == Preferences.Default.Get(preferenceKey, defaultId)) ?? all[0];

    public void Save(ColorPalette palette) => Preferences.Default.Set(preferenceKey, palette.Id);

    public void ApplyTo(ResourceDictionary resources) => ApplyTo(resources, Current);

    /// <summary>Writes the theme's colours into <paramref name="resources"/>, the unselected-tab tint of a Primary tab bar, the error colours, and the aliases the toolkit's error page reads (always the dark values: that modal ignores the app theme).</summary>
    public void ApplyTo(ResourceDictionary resources, ColorPalette palette)
    {
        foreach (var (key, hex) in palette.Colors)
            resources[key] = Color.FromArgb(hex);

        Color Of(string key) => Color.FromArgb(palette.Colors[key]);

        // Unselected tabs on the Primary tab bar: OnPrimary at reduced alpha.
        resources["OnPrimaryMutedLight"] = Of("OnPrimaryLight").WithAlpha(0.72f);
        resources["OnPrimaryMutedDark"] = Of("OnPrimaryDark").WithAlpha(0.72f);

        resources["ErrorLight"] = Color.FromArgb("#BA1A1A");
        resources["ErrorDark"] = Color.FromArgb("#FFB4AB");

        resources[ResourceDictionaryErrorPageTheme.KeyBackground] = Of("SurfaceDark");
        resources[ResourceDictionaryErrorPageTheme.KeyAccent] = Of("PrimaryDark");
        resources[ResourceDictionaryErrorPageTheme.KeyOnAccent] = Of("OnPrimaryDark");
        resources[ResourceDictionaryErrorPageTheme.KeySurface] = Of("SurfaceContainerDark");
        resources[ResourceDictionaryErrorPageTheme.KeyOnSurface] = Of("OnSurfaceDark");
        resources[ResourceDictionaryErrorPageTheme.KeyMuted] = Of("OnSurfaceVariantDark");

        extras?.Invoke(resources, palette);
    }
}
