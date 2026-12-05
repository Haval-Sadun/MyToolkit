using Microsoft.Maui.Storage;

namespace MyToolkit.Storage;

/// <summary><see cref="ISheetPreferences"/> over MAUI Preferences.</summary>
public sealed class MauiSheetPreferences : ISheetPreferences
{
    public int GetInt(string key, int fallback) => Preferences.Default.Get(key, fallback);

    public bool GetBool(string key, bool fallback) => Preferences.Default.Get(key, fallback);

    public void SetInt(string key, int value) => Preferences.Default.Set(key, value);

    public void SetBool(string key, bool value) => Preferences.Default.Set(key, value);
}
