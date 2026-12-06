using MyToolkit.Controls.Sheets;
using MyToolkit.Localization;
using MyToolkit.Services;
using MyToolkit.Services.Popups;
using MyToolkit.Storage;

namespace MyToolkit.Backup;

/// <summary>What happens to a backup that has been checked and is waiting: add it to the current data (when the app can) or replace the data with it, and restart so every screen shows the result.
/// Shared by every way a backup arrives: picked, beamed over Wi-Fi, or opened from another app.</summary>
public sealed class BackupRestoreFlow(BackupService backups, IPopupPresenter popups)
{
    // Material icon glyphs: add, swap_horiz.
    private const string AddGlyph = "";
    private const string SwapGlyph = "";

    /// <summary>Checks a backup file already on this device, then goes on to <see cref="ApplyAsync"/>. A file that is not a usable backup is explained, not thrown.</summary>
    public async Task OfferFileAsync(string localZip)
    {
        BackupContents contents;
        try
        {
            contents = await backups.PrepareFileAsync(localZip);
        }
        catch (InvalidBackupException ex)
        {
            await popups.AlertAsync(Localizer.Get(ex.ResourceKey), Localizer.Get("Toolkit_Backup_CantRestore"));
            return;
        }
        catch (Exception)
        {
            // The log already holds the stage and the cause.
            await popups.AlertAsync(Localizer.Get("Toolkit_Backup_AddFailed"), Localizer.Get("Toolkit_Backup_CantRestore"));
            return;
        }

        await ApplyAsync(contents);
    }

    /// <summary>The add-or-replace choice for a checked backup (replace only when the app cannot add), then the work and the restart.</summary>
    public async Task ApplyAsync(BackupContents contents)
    {
        var made = contents.Manifest.CreatedAt.LocalDateTime.ToString("f");
        if (backups.CanMerge)
        {
            var options = new List<ChoiceOption<string>>
            {
                new("add", Localizer.Get("Toolkit_Backup_ModeAdd"), Localizer.Get("Toolkit_Backup_ModeAddDetail"), AddGlyph, BadgeIsIcon: true),
                new("replace", Localizer.Get("Toolkit_Backup_ModeReplace"), Localizer.Get("Toolkit_Backup_ModeReplaceDetail"), SwapGlyph, BadgeIsIcon: true),
            };

            // No choice is marked: neither is the "current" one, the sheet only asks.
            var mode = (await popups.ChooseAsync(Localizer.Format("Toolkit_Backup_ModeTitle", made), options, string.Empty))?.Value;
            if (mode is null)
            {
                backups.DiscardPrepared();
                return;
            }

            if (mode == "add")
            {
                await AddAsync();
                return;
            }
        }

        var confirmed = await popups.ConfirmAsync(
            Localizer.Get("Toolkit_Backup_RestoreTitle"), Localizer.Format("Toolkit_Backup_ReplaceBody", made), Localizer.Get("Toolkit_Backup_ReplaceAction"), Localizer.Get("Common_Cancel"), isDestructive: true);
        if (!confirmed)
        {
            backups.DiscardPrepared();
            return;
        }

        // The settings travel with the restore and are applied only if the swap happens at the next launch.
        backups.Commit(contents);
        await RestartAsync();
    }

    /// <summary>Adds the prepared backup to the current data — nothing here is removed — then restarts so every screen shows it.</summary>
    private async Task AddAsync()
    {
        BackupMergeResult result;
        try
        {
            result = await backups.MergePreparedAsync();
        }
        catch (InvalidBackupException ex)
        {
            await popups.AlertAsync(Localizer.Get(ex.ResourceKey), Localizer.Get("Toolkit_Backup_CantAdd"));
            return;
        }
        catch (Exception)
        {
            // The log already holds the stage, the cause and the effect; the listener needs the outcome.
            await popups.AlertAsync(Localizer.Get("Toolkit_Backup_AddFailed"), Localizer.Get("Toolkit_Backup_CantAdd"));
            return;
        }

        if (result.Total == 0)
        {
            await popups.AlertAsync(Localizer.Get("Toolkit_Backup_AddedNothing"), Localizer.Get("Toolkit_Backup_AddedTitle"));
        }
        else
        {
            var note = Localizer.Get(AppRestarter.IsSupported ? "Toolkit_Backup_Report_Restart" : "Toolkit_Backup_RestartNeeded");
            await popups.CustomSheetAsync<bool>(Localizer.Get("Toolkit_Backup_AddedTitle"), close => new BackupReportSheetView(result, note, close));
        }

        await RestartAsync();
    }

    private async Task RestartAsync()
    {
        if (!AppRestarter.IsSupported)
        {
            await popups.AlertAsync(Localizer.Get("Toolkit_Backup_RestartNeeded"), Localizer.Get("Toolkit_Backup_RestartNeededTitle"));
            return;
        }

        AppRestarter.Restart();
    }
}
