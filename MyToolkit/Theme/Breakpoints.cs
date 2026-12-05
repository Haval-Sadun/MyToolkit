namespace MyToolkit.Theme;

/// <summary>Width classes shared by every app, in dip. Width, not orientation: tablets and desktop windows have no reliable "landscape".</summary>
public static class Breakpoints
{
    /// <summary>From this width, content that is stacked on a phone can sit side by side.</summary>
    public const double Wide = 900;

    public static bool IsWide(double width) => width >= Wide;

    /// <summary>How many tiles of <paramref name="tileWidth"/> fit in <paramref name="available"/> with <paramref name="spacing"/> between them (at least one; all of them when the width is unbounded).</summary>
    public static int Columns(double available, double tileWidth, double spacing)
    {
        if (double.IsInfinity(available) || double.IsNaN(available))
            return int.MaxValue;

        return Math.Max(1, (int)Math.Floor((available + spacing) / (tileWidth + spacing)));
    }
}
