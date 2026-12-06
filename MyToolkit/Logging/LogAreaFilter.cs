namespace MyToolkit.Logging;

/// <summary>The area chips of an in-app diagnostics screen: each area is a set of log-line markers (such as <c>"] cache."</c>, which finds the lines of the cache after the level), and a chip filters the event list to its area. Platform-free.</summary>
public sealed class LogAreaFilter
{
    /// <summary>The chip that shows every line.</summary>
    public const string All = "All";

    private readonly Dictionary<string, string[]> _markers;
    private readonly string[] _areas;

    /// <param name="areas">Area name to the markers whose presence in a line puts it in that area; the order given is the order of the chips.</param>
    public LogAreaFilter(IEnumerable<KeyValuePair<string, string[]>> areas)
    {
        var list = areas.ToList();
        _markers = new Dictionary<string, string[]>(list, StringComparer.Ordinal);
        _areas = [All, .. list.Select(a => a.Key).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Chip labels in display order, All first.</summary>
    public IReadOnlyList<string> Areas => _areas;

    /// <summary>Every marker of every area: what a log reader must keep when it drops other lines.</summary>
    public IEnumerable<string> AllMarkers => _markers.Values.SelectMany(markers => markers);

    /// <summary>True when <paramref name="line"/> belongs to <paramref name="area"/> (everything matches All).</summary>
    public bool Matches(string line, string area)
    {
        if (area == All)
            return true;

        return _markers.TryGetValue(area, out var markers) && markers.Any(marker => line.Contains(marker, StringComparison.Ordinal));
    }
}
