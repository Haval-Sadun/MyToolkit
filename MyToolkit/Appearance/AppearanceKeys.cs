namespace MyToolkit.Appearance;

/// <summary>The resource keys the Appearance screen reads from the app's strings. <c>UseAppearance</c> registers the English texts below as defaults, so the screen works before the app translates it; a key the app defines wins (an app's text may use {0} for the app name and {1} for a theme's, see the README).</summary>
public static class AppearanceKeys
{
    public const string Prefix = "Toolkit_Appearance_";

    private static readonly Dictionary<string, string> Texts = new()
    {
        ["Title"] = "Appearance",
        ["ColorTheme"] = "Color theme",
        ["ColorThemeHint"] = "Accent and background colors",
        ["Language"] = "Language",
        ["LanguageHint"] = "Takes effect the next time you open {0}",
        ["LanguageSubtitle"] = "Used for menus, buttons and messages",
        ["LanguageSystem"] = "System default",
        ["LanguageSystemHint"] = "Follows your device",
        ["LanguageRestartNote"] = "The app restarts to apply a new language.",
        ["LanguageRestartMessage"] = "The new language is used after {0} restarts.",
        ["RestartTitle"] = "Restart to apply",
        ["RestartNow"] = "Restart now",
        ["Later"] = "Later",
        ["Apply"] = "Apply",
        ["ThemeRestartNote"] = "The new theme is used after a restart.",
        ["ThemeNextTime"] = "\"{0}\" will be applied the next time you open {1}.",
        ["ThemeRestart"] = "\"{0}\" applies when {1} restarts.",
    };

    /// <summary>Every key in full, for an app that translates the screen.</summary>
    public static IReadOnlyList<string> Required { get; } = Texts.Keys.Select(name => Prefix + name).ToArray();

    /// <summary>The English defaults, by full key.</summary>
    public static IReadOnlyDictionary<string, string> English { get; } = Texts.ToDictionary(pair => Prefix + pair.Key, pair => pair.Value);
}
