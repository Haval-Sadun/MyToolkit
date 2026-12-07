using MyToolkit.ViewModels;

namespace MyToolkit.Appearance;

/// <summary>The Appearance screen of the settings: its view, its view-model and its row in the hub. <c>o.UseAppearance(...)</c> registers it; an app that wants another title, icon or place derives from it and uses <c>UseAppearance&lt;TSection&gt;(...)</c>.</summary>
public class AppearanceSection(AppearanceOptions options) : SettingsSection<AppearanceView, AppearanceViewModel>
{
    public override string TitleKey => "Toolkit_Appearance_Title";

    public override string? Glyph => "\ue40a";

    public override int Order => 10;

    public override Task<string?> GetSummaryAsync()
    {
        var parts = new List<string>();
        if (options.Palettes is { } palettes)
            parts.Add(palettes.Current.Name);

        if (options.Language is { } language)
            parts.Add(AppearanceViewModel.LanguageName(language, language.Code));

        return Text(string.Join(" \u00b7 ", parts));
    }
}
