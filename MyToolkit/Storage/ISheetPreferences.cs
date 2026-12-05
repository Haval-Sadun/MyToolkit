namespace MyToolkit.Storage;

/// <summary>Remembered sheet values; the app backs it with MAUI Preferences, tests with a dictionary.</summary>
public interface ISheetPreferences
{
    int GetInt(string key, int fallback);

    bool GetBool(string key, bool fallback);

    void SetInt(string key, int value);

    void SetBool(string key, bool value);
}
