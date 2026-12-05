using CommunityToolkit.Mvvm.ComponentModel;
using MyToolkit.Localization;
using MyToolkit.Services.Navigation;

namespace MyToolkit.ViewModels;

/// <summary>Base of a settings hub: one row per <see cref="SettingsSection"/> that has an icon, in section order, each with a one-line summary of what is set inside it. On a wide screen the hub is a master-detail layout: this list on the start quarter and the chosen section beside it, so a tap selects and nothing is pushed.</summary>
/// <remarks>The app derives it for its own extra rows and commands; the page derives <see cref="MyToolkit.Views.SettingsHubPage"/>.</remarks>
public abstract partial class SettingsHubViewModel : ToolkitViewModel
{
    private readonly SettingsSectionNavigator _navigator;

    protected SettingsHubViewModel(IEnumerable<SettingsSection> sections, SettingsSectionNavigator navigator)
    {
        _navigator = navigator;
        Rows = sections.Where(section => section.Glyph is not null).OrderBy(section => section.Order).Select((section, index) => new SettingsHubRow(section, index > 0, OpenRowAsync)).ToList();
        // Through the setter: its change hook refreshes the rows.
        Selected = Rows[0].Section;
    }

    public IReadOnlyList<SettingsHubRow> Rows { get; }

    /// <summary>Set by the page from its width: the list and the chosen section side by side.</summary>
    [ObservableProperty]
    public partial bool IsWide { get; set; }

    /// <summary>The section open in the right pane.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedTitle))]
    public partial SettingsSection Selected { get; set; }

    public string SelectedTitle => Localizer.Get(Selected.TitleKey);

    partial void OnIsWideChanged(bool value) => RefreshRows();

    partial void OnSelectedChanged(SettingsSection value) => RefreshRows();

    // A row is highlighted only in the two-pane layout; the chevron says "opens a page" where a tap does.
    private void RefreshRows()
    {
        foreach (var row in Rows)
        {
            row.IsSelected = IsWide && row.Section == Selected && row.Section.SelectsInPane;
            row.ShowChevron = !IsWide || !row.Section.SelectsInPane;
        }
    }

    /// <summary>Wide: selects the section. Narrow, or a section that opens on its own: opens its screen.</summary>
    private Task OpenRowAsync(SettingsHubRow row)
    {
        if (!IsWide || !row.Section.SelectsInPane)
            return _navigator.OpenSectionAsync(row.Section);

        Selected = row.Section;
        return Task.CompletedTask;
    }

    // The summaries are read again every time the hub shows: a sub-page may have changed what they say.
    public override void OnAppearing()
    {
        // One task per row: a slow summary must not hold up the others.
        foreach (var row in Rows)
            _ = RefreshSummaryAsync(row);
    }

    // Null keeps the line it had (a summary that could not be read).
    private static async Task RefreshSummaryAsync(SettingsHubRow row)
    {
        var text = await row.Section.GetSummaryAsync();
        if (text is not null)
            row.Summary = text;
    }
}
