using MyToolkit.Localization;
using MyToolkit.ViewModels;

namespace MyToolkit.Backup;

/// <summary>The Backup and restore screen of the settings: its view, its view-model and its row in the hub. <c>o.UseBackup&lt;T&gt;()</c> registers it; an app that wants another title, icon or place derives from it and uses <c>UseBackup&lt;T, TSection&gt;()</c>.</summary>
public class BackupSection : SettingsSection<BackupView, BackupViewModel>
{
    public override string TitleKey => "Toolkit_Backup_Section";

    public override string? Glyph => "";

    public override int Order => 50;

    public override Task<string?> GetSummaryAsync() => Text(Localizer.Get("Toolkit_Backup_SectionHint"));
}
