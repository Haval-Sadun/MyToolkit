namespace MyToolkit.Theme;

/// <summary>Width classes shared by every app, in dip. Width, not orientation: tablets and desktop windows have no reliable "landscape".</summary>
public static class Breakpoints
{
    public const double DefaultWide = 900;

    /// <summary>From this width, content that is stacked on a phone can sit side by side. Set once at startup with <c>options.WideFrom</c>.</summary>
    public static double Wide { get; internal set; } = DefaultWide;

    public static bool IsWide(double width) => width >= Wide;

    /// <summary>How many tiles of <paramref name="tileWidth"/> fit in <paramref name="available"/> with <paramref name="spacing"/> between them (at least one; all of them when the width is unbounded).</summary>
    public static int Columns(double available, double tileWidth, double spacing)
    {
        if (double.IsInfinity(available) || double.IsNaN(available))
            return int.MaxValue;

        return Math.Max(1, (int)Math.Floor((available + spacing) / (tileWidth + spacing)));
    }
}
