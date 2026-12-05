namespace MyToolkit.Theme;

/// <summary>How many columns a grid of fixed-size cells gets for the width it has, so a wide desktop window shows more cells per row instead of stretching a phone layout.</summary>
public static class AdaptiveGrid
{
    /// <param name="width">Width available to the grid (dip); 0 or less keeps the phone layout.</param>
    /// <param name="minCellWidth">Narrowest a cell may get (dip).</param>
    /// <param name="phoneSpan">Columns on a phone, which is also the least ever used.</param>
    /// <param name="maxSpan">Never more than this many columns, however wide the window.</param>
    public static int Span(double width, double minCellWidth, int phoneSpan, int maxSpan = 12)
    {
        if (width <= 0 || minCellWidth <= 0)
            return phoneSpan;

        return Math.Clamp((int)Math.Floor(width / minCellWidth), phoneSpan, Math.Max(phoneSpan, maxSpan));
    }
}
