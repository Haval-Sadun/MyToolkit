namespace MyToolkit.Theme;

/// <summary>Decorative accents for things with no artwork (folders, mood tiles). Mid-tone hues that read on both light and dark surfaces.</summary>
public static class AccentPalette
{
    public static readonly IReadOnlyList<Color> Colors =
    new Color[]
    {
        Color.FromArgb("#D85A30"), Color.FromArgb("#1D9E75"), Color.FromArgb("#7F77DD"), Color.FromArgb("#D4537E"),
        Color.FromArgb("#378ADD"), Color.FromArgb("#BA7517"), Color.FromArgb("#639922"), Color.FromArgb("#E24B4A"),
    };

    /// <summary>The same color for the same key on every launch — string.GetHashCode is randomized per process, so FNV-1a instead.</summary>
    public static Color ForKey(string key)
    {
        var hash = 2166136261;
        foreach (var c in key)
            hash = (hash ^ c) * 16777619;
        return Colors[(int)(hash % (uint)Colors.Count)];
    }

    /// <summary>A soft tint of <paramref name="accent"/> for a tile background — alpha, not a fixed light color, so it works on dark surfaces too.</summary>
    public static Color Tint(Color accent) => accent.WithAlpha(0.18f);
}
