namespace MyToolkit.Controls;

/// <summary>Where marks along a track are drawn: pure and platform-free, so the rules are tested without a screen.</summary>
public static class MarkLayout
{
    /// <summary>The left edge (dip) of each mark to draw, nearest the start first.</summary>
    /// <param name="marks">Positions along the track, in the same unit as <paramref name="maximum"/> (seconds, items, bytes).</param>
    /// <param name="maximum">The value at the end of the track; 0 or less draws nothing.</param>
    /// <param name="width">The track's width in dip.</param>
    /// <param name="markWidth">How wide one mark is.</param>
    /// <param name="mergeBelow">Marks closer than this many dip would read as one, so only the first is kept.</param>
    /// <param name="maxMarks">Only this many marks (the earliest) are considered.</param>
    public static IReadOnlyList<double> Positions(IEnumerable<double> marks, double maximum, double width, double markWidth, double mergeBelow, int maxMarks)
    {
        if (maximum <= 0 || width <= markWidth)
            return [];

        var room = width - markWidth;
        var result = new List<double>();
        var last = double.NegativeInfinity;
        foreach (var mark in marks.Order().Take(maxMarks))
        {
            var x = Math.Clamp(mark / maximum, 0, 1) * room;
            if (x - last < mergeBelow)
                continue;

            last = x;
            result.Add(x);
        }

        return result;
    }
}
