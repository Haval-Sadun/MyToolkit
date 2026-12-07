using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyToolkit.Controls.Sheets;
using MyToolkit.Diagnostics;
using MyToolkit.Localization;
using MyToolkit.Services;
using MyToolkit.Services.Popups;
using MyToolkit.Theme;
using MyToolkit.ViewModels;

namespace MyToolkit.Appearance;

/// <summary>What an app tells <c>UseAppearance</c>.</summary>
/// <param name="Palettes">The colour themes; null leaves the theme row out.</param>
/// <param name="Language">The interface language and its list; null leaves the language row out.</param>
/// <param name="RestartWarningKey">Resource key of one more sentence for the colour theme's restart question (what the restart interrupts); null for none.</param>
public sealed record AppearanceOptions(ColorPaletteSet? Palettes, LanguageSettings? Language, string? RestartWarningKey);

/// <summary>Appearance: the colour theme and the interface language. Both apply on the next launch, and a restart is offered right away.</summary>
public sealed partial class AppearanceViewModel(AppearanceOptions options, IPopupPresenter popups) : ToolkitViewModel
{
    private const string SmartphoneGlyph = "";

    /// <summary>The saved choice, which may not be the one on screen yet, since themes apply at launch.</summary>
    [ObservableProperty]
    private string colorThemeText = options.Palettes?.Current.Name ?? string.Empty;

    /// <summary>Accent of the saved theme, shown as a swatch next to its name.</summary>
    [ObservableProperty]
    private Color colorThemeSeed = options.Palettes is { } set ? Color.FromArgb(set.Current.Colors["Seed"]) : Colors.Transparent;

    /// <summary>The saved interface language, written in itself; "System default" (in the current language) when none was chosen.</summary>
    [ObservableProperty]
    private string languageText = LanguageName(options.Language, options.Language?.Code);

    public bool HasColorTheme => options.Palettes is not null;

    public bool HasLanguage => options.Language is not null;

    /// <summary>The line between the two rows, shown only when both are.</summary>
    public bool HasBoth => HasColorTheme && HasLanguage;

    /// <summary>When a new language takes effect, naming the app.</summary>
    public string LanguageHint { get; } = Localizer.Format("Toolkit_Appearance_LanguageHint", AppIdentity.Name);

    /// <summary>A language's own name; shared with the section's summary.</summary>
    internal static string LanguageName(LanguageSettings? language, string? code) => language?.Catalog.Choices.FirstOrDefault(choice => choice.Code == code)?.NativeName ?? Localizer.Get("Toolkit_Appearance_LanguageSystem");

    /// <summary>Picks the interface language. Pages read their text as they load, so the new one is used after a restart, which is offered right away.</summary>
    [RelayCommand]
    private async Task ChooseLanguageAsync()
    {
        if (options.Language is not { } language)
            return;

        var current = language.Code;
        var appName = AppIdentity.Name;
        var choices = language.Catalog.Choices.Select(choice =>
        {
            var title = choice.NativeName ?? Localizer.Get("Toolkit_Appearance_LanguageSystem");
            return new ChoiceOption<string>(choice.Code, title, LanguageDetail(choice, title), choice.Badge ?? (choice.Code == LanguageCatalog.System ? SmartphoneGlyph : choice.Code.ToUpperInvariant()), choice.Code == LanguageCatalog.System);
        }).ToList();

        // A language is used after a restart: say so before it is chosen, not only after.
        var note = AppRestarter.IsSupported ? Localizer.Get("Toolkit_Appearance_LanguageRestartNote") : Localizer.Format("Toolkit_Appearance_LanguageRestartMessage", appName);
        if (await popups.ChooseAsync(Localizer.Get("Toolkit_Appearance_Language"), choices, current, Localizer.Get("Toolkit_Appearance_LanguageSubtitle"), note) is not { } picked || picked.Value == current)
            return;

        language.Code = picked.Value;
        LanguageText = LanguageName(language, picked.Value);
        await OfferRestartAsync(Localizer.Format("Toolkit_Appearance_LanguageRestartMessage", appName));
    }

    /// <summary>The language named in the app's own language, so it can be told apart without reading its script. Null when it would only repeat the title.</summary>
    private static string? LanguageDetail(LanguageChoice choice, string title)
    {
        var detail = choice.Code == LanguageCatalog.System ? Localizer.Get("Toolkit_Appearance_LanguageSystemHint") : choice.DetailKey is { } key ? Localizer.Get(key) : null;
        return detail == title ? null : detail;
    }

    /// <summary>Picks a colour theme. Pages resolve colours once at load, so the change applies on the next launch.</summary>
    [RelayCommand]
    private async Task ChooseColorThemeAsync()
    {
        if (options.Palettes is not { } palettes)
            return;

        var saved = palettes.Current;

        // A View rather than an OptionSheet: it shows a round swatch per theme and a preview of the chosen one.
        var picker = new PaletteSheetView(palettes.All, saved);
        var apply = await popups.ActionModalAsync(Localizer.Get("Toolkit_Appearance_ColorTheme"), picker, Localizer.Get("Toolkit_Appearance_Apply"), "");
        var chosen = picker.Selected;
        if (!apply || chosen == saved)
            return;

        palettes.Save(chosen);
        ColorThemeText = chosen.Name;
        ColorThemeSeed = Color.FromArgb(chosen.Colors["Seed"]);

        var appName = AppIdentity.Name;
        if (!AppRestarter.IsSupported)
        {
            await popups.AlertAsync(Localizer.Format("Toolkit_Appearance_ThemeNextTime", chosen.Name, appName), Localizer.Get("Toolkit_Appearance_RestartTitle"));
            return;
        }

        var message = Localizer.Format("Toolkit_Appearance_ThemeRestart", chosen.Name, appName);
        if (options.RestartWarningKey is { } warning)
            message = $"{message} {Localizer.Get(warning)}";

        await OfferRestartAsync(message);
    }

    // Closing the app isn't enough on Android (the process survives), so offer a real restart.
    private async Task OfferRestartAsync(string message)
    {
        var restart = AppRestarter.IsSupported && await popups.ConfirmAsync(Localizer.Get("Toolkit_Appearance_RestartTitle"), message, Localizer.Get("Toolkit_Appearance_RestartNow"), Localizer.Get("Toolkit_Appearance_Later"));
        if (restart)
            AppRestarter.Restart();
    }
}
