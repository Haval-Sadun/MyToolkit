using Microsoft.Maui.Storage;

namespace MyToolkit.Storage;

/// <summary>A small state kept in the app's preferences as one text, under its own key.</summary>
public sealed class PreferencesTextStorage(string key) : ITextStorage
{
    public string? Load() => Preferences.Default.Get<string?>(key, null);

    public void Save(string text) => Preferences.Default.Set(key, text);
}
