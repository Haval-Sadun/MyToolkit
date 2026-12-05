using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyToolkit.Localization;

namespace MyToolkit.ViewModels;

/// <summary>One row of the hub's list: what a <see cref="SettingsSection"/> shows there and how it looks in the two-pane layout.</summary>
public sealed partial class SettingsHubRow(SettingsSection section, bool showDivider, Func<SettingsHubRow, Task> open) : ObservableObject
{
    public SettingsSection Section { get; } = section;

    public string Title { get; } = Localizer.Get(section.TitleKey);

    public string Glyph { get; } = section.Glyph ?? string.Empty;

    public bool ShowDivider { get; } = showDivider;

    [ObservableProperty]
    public partial string Summary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowChevron { get; set; } = true;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [RelayCommand]
    private Task OpenAsync() => open(this);
}
