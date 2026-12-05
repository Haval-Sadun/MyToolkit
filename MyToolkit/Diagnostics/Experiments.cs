namespace MyToolkit.Diagnostics;

/// <summary>Switches for bisecting a crash without rebuilding: the environment variable <c>{APPNAME}_EXPERIMENT</c> (see <see cref="AppIdentity.EnvironmentPrefix"/>) holds a comma list the app gives meaning to. Windows only; elsewhere, before <c>UseMyToolkit</c> and when the variable is unset, every check is a false and costs nothing.</summary>
public static class Experiments
{
    private static HashSet<string> _active = [];

    /// <summary>The switches that are on.</summary>
    public static IReadOnlyCollection<string> Enabled => _active;

    public static bool Has(string name) => _active.Count > 0 && _active.Contains(name);

    // Called by UseMyToolkit once the app name is known.
    internal static void Load()
    {
#if WINDOWS
        var raw = AppIdentity.EnvironmentVariable("EXPERIMENT");
        _active = string.IsNullOrWhiteSpace(raw) ? [] : new HashSet<string>(raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase);
#endif
    }
}
