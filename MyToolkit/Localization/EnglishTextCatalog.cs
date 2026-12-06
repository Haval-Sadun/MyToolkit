namespace MyToolkit.Localization;

/// <summary>Shows text that platform-free code produced in plain English in the language the user chose. An engine, a statistics module or a download queue keeps its messages as English strings (so its tests assert on readable text and it needs no resources); the screens run them through one catalog that maps each to a resource key. Text with no entry (a file name, a number) comes back unchanged. Platform-free.</summary>
/// <remarks>Add every English message once, next to the code that produces it or in one table: <c>new EnglishTextCatalog { ["End of song"] = "Sleep_EndOfSong" }</c>. <see cref="MissingKeys"/> lets a test fail when a mapped key is absent from the resources.</remarks>
public sealed class EnglishTextCatalog(Func<string, string>? lookup = null)
{
    private readonly Dictionary<string, string> _keys = new(StringComparer.Ordinal);
    private readonly Func<string, string> _lookup = lookup ?? (key => Localizer.Get(key));

    /// <summary>Maps an English message to the resource key that holds its translation.</summary>
    public string this[string english]
    {
        set => _keys[english] = value;
    }

    public void Add(string english, string key) => _keys[english] = key;

    /// <summary>The translation, or <paramref name="english"/> itself when it has no entry.</summary>
    public string T(string english) => _keys.TryGetValue(english, out var key) ? _lookup(key) : english;

    public string? TOrNull(string? english) => english is null ? null : T(english);

    /// <summary>The mapped keys for which <paramref name="exists"/> is false, so a test can fail when the resources lack one.</summary>
    public IEnumerable<string> MissingKeys(Func<string, bool> exists) => _keys.Values.Where(key => !exists(key)).Distinct();
}
