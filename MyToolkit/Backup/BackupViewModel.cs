using CommunityToolkit.Mvvm.Input;
using MyToolkit.Localization;
using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Services.Beam;
using MyToolkit.Services.Popups;
using MyToolkit.Services.Qr;
using MyToolkit.Services.Toasts;
using MyToolkit.Storage;
using MyToolkit.ViewModels;

namespace MyToolkit.Backup;

/// <summary>Backup and restore: save the Library and settings to a file, bring a backup back (added to or replacing the Library), or undo the last restore.</summary>
public sealed partial class BackupViewModel(BackupService backups, BackupRestoreFlow flow, IQrScanner scanner, IPopupPresenter popups) : ToolkitViewModel
{
    /// <summary>Saves the Library and settings as one zip, at a place the user picks.</summary>
    [RelayCommand]
    private Task BackUpLibraryAsync() => RunSafeAsync(
        async () =>
        {
            if (await backups.BackUpAsync())
                AppToast.Show(Localizer.Get("Toolkit_Backup_Saved"));
        },
        errorMsg: Localizer.Get("Toolkit_Backup_ActionFailed"),
        context: "back up library");

    /// <summary>Whether a restore left the Library it replaced, which can be brought back.</summary>
    public bool HasPreviousLibrary { get; } = backups.HasPreviousData;

    /// <summary>Swaps the Library from before the last restore back in; the current one is kept the same way, so this can be undone too.</summary>
    [RelayCommand]
    private Task RestorePreviousLibraryAsync() => RunSafeAsync(
        async () =>
        {
            var confirmed = await popups.ConfirmAsync(
                Localizer.Get("Toolkit_Backup_PreviousTitle"), Localizer.Get("Toolkit_Backup_PreviousBody"), Localizer.Get("Toolkit_Backup_PreviousAction"), Localizer.Get("Common_Cancel"), isDestructive: true);
            if (!confirmed || !backups.StagePreviousData())
                return;

            if (!AppRestarter.IsSupported)
            {
                await popups.AlertAsync(Localizer.Get("Toolkit_Backup_RestartNeeded"), Localizer.Get("Toolkit_Backup_RestartNeededTitle"));
                return;
            }

            AppRestarter.Restart();
        },
        errorMsg: Localizer.Get("Toolkit_Backup_ActionFailed"),
        context: "bring back the previous library");

    /// <summary>Checks a chosen backup, then either adds it to the Library or, after a confirmation, replaces the Library (restarting to swap it in).</summary>
    [RelayCommand]
    private Task ImportBackupAsync() => RunSafeAsync(
        async () =>
        {
            BackupContents? contents;
            try
            {
                contents = await backups.PickAndPrepareAsync();
            }
            catch (InvalidBackupException ex)
            {
                await popups.AlertAsync(Localizer.Get(ex.ResourceKey), Localizer.Get("Toolkit_Backup_CantRestore"));
                return;
            }

            if (contents is null)
                return;

            await flow.ApplyAsync(contents);
        },
        errorMsg: Localizer.Get("Toolkit_Backup_ActionFailed"),
        context: "restore library backup");

    /// <summary>Offers a backup file over Wi-Fi: a code on screen, the other phone finds this one, proves the code and takes the file (encrypted with it). Ends after one transfer, five wrong codes or five minutes.</summary>
    [RelayCommand]
    private Task SendOverWifiAsync() => RunSafeAsync(
        async () =>
        {
            if (BeamReceiver.LocalAddress() is not { } address)
            {
                await popups.AlertAsync(Localizer.Get("Toolkit_Backup_BeamNoWifi"), Localizer.Get("Toolkit_Backup_Row_BeamSend"));
                return;
            }

            var zip = await backups.CreateForSendingAsync();
            BeamSender sender;
            try
            {
                sender = new BeamSender(backups.BeamProtocol, zip, backups.BeamProtocol.NewCode(), TimeSpan.FromMinutes(5));
            }
            finally
            {
                // The sender holds the bytes; the file is not needed (nor left lying around).
                BackupServiceBase.DeleteQuietly(zip);
            }

            using (sender)
            {
                var outcome = await popups.CustomSheetAsync<BeamOutcome?>(Localizer.Get("Toolkit_Backup_Row_BeamSend"), close => new BeamSendSheetView(sender, sender.Code, $"{address}:{sender.Port}", BeamLink.Format(backups.BeamProtocol, address, sender.Port, sender.Code), close));
                switch (outcome)
                {
                    case BeamOutcome.Sent:
                        AppToast.Show(Localizer.Get("Toolkit_Backup_BeamSent"));
                        break;
                    case BeamOutcome.TimedOut:
                        await popups.AlertAsync(Localizer.Get("Toolkit_Backup_BeamTimedOut"), Localizer.Get("Toolkit_Backup_Row_BeamSend"));
                        break;
                    case BeamOutcome.TooManyAttempts:
                        await popups.AlertAsync(Localizer.Get("Toolkit_Backup_BeamTooMany"), Localizer.Get("Toolkit_Backup_Row_BeamSend"));
                        break;
                }
            }
        },
        errorMsg: Localizer.Get("Toolkit_Backup_ActionFailed"),
        context: "send backup over wifi");

    /// <summary>Takes a backup beamed from another phone, then goes through the same add-or-replace choice as a picked file.</summary>
    [RelayCommand]
    private Task ReceiveOverWifiAsync() => RunSafeAsync(
        async () =>
        {
            // The scanner opens straight away; a good code starts the transfer at once. Backing out of it leaves the typed code.
            var (code, address) = scanner.IsAvailable ? await ScanBeamAsync() : (null, string.Empty);
            if (code is null)
                (code, address) = await AskBeamAsync();

            if (code is null)
                return;

            AppToast.Show(Localizer.Get("Toolkit_Backup_BeamSearching"));
            BackupContents contents;
            try
            {
                var received = await backups.ReceiveBeamAsync(code, address);
                contents = await backups.PrepareFileAsync(received);
            }
            catch (BeamException ex)
            {
                var key = ex.Failure switch
                {
                    BeamFailure.WrongCode => "Toolkit_Backup_BeamWrongCode",
                    BeamFailure.Damaged => "Toolkit_Backup_BeamDamaged",
                    _ => "Toolkit_Backup_BeamNotFound",
                };
                await popups.AlertAsync(Localizer.Get(key), Localizer.Get("Toolkit_Backup_Row_BeamReceive"));
                return;
            }
            catch (InvalidBackupException ex)
            {
                await popups.AlertAsync(Localizer.Get(ex.ResourceKey), Localizer.Get("Toolkit_Backup_CantRestore"));
                return;
            }

            await flow.ApplyAsync(contents);
        },
        errorMsg: Localizer.Get("Toolkit_Backup_ActionFailed"),
        context: "receive backup over wifi");

    /// <summary>Reads the QR code on the sending phone: it carries both the address and the code. Null code when the user backed out or the scan did not work.</summary>
    private async Task<(string? Code, string Address)> ScanBeamAsync()
    {
        string? text;
        try
        {
            text = await scanner.ScanAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            ServiceHelper.GetSafe<AppLogger>()?.LogBestEffortFailure(ex, "scan the beam QR code");
            await popups.AlertAsync(Localizer.Get("Toolkit_Backup_BeamScanFailed"), Localizer.Get("Toolkit_Backup_Row_BeamReceive"));
            return (null, string.Empty);
        }

        if (text is null)
            return (null, string.Empty);

        if (!BeamLink.TryParse(backups.BeamProtocol, text, out var endpoint, out var code))
        {
            await popups.AlertAsync(Localizer.Get("Toolkit_Backup_BeamNotACode"), Localizer.Get("Toolkit_Backup_Row_BeamReceive"));
            return (null, string.Empty);
        }

        return (code, endpoint.ToString());
    }

    /// <summary>Asks for the code shown on the sending phone, and its address for when the phone is not found by itself.</summary>
    private async Task<(string? Code, string Address)> AskBeamAsync()
    {
        var target = await popups.CustomSheetAsync<BeamTarget>(Localizer.Get("Toolkit_Backup_Row_BeamReceive"), close => new BeamReceiveSheetView(close));
        return target is null ? (null, string.Empty) : (target.Code, target.Address);
    }

    /// <summary>For a backup kept in the cloud or on a server: asks for its link, downloads it, then goes through the same add-or-replace choice as a picked file.</summary>
    [RelayCommand]
    private Task ImportFromLinkAsync() => RunSafeAsync(
        async () =>
        {
            var address = await popups.CustomSheetAsync<Uri>(Localizer.Get("Toolkit_Backup_Row_ImportLink"), close => new BackupLinkSheetView(close));
            if (address is null)
                return;

            AppToast.Show(Localizer.Get("Toolkit_Backup_LinkDownloading"));
            string received;
            try
            {
                received = await backups.DownloadAsync(address);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or InvalidBackupException)
            {
                await popups.AlertAsync(Localizer.Get("Toolkit_Backup_LinkFailed"), Localizer.Get("Toolkit_Backup_Row_ImportLink"));
                return;
            }

            await flow.OfferFileAsync(received);
        },
        errorMsg: Localizer.Get("Toolkit_Backup_ActionFailed"),
        context: "import backup from a link");

    /// <summary>Hands a fresh backup to the system share sheet: Nearby Share, a messenger, a cloud folder, mail. On the other phone, Restore picks it up.</summary>
    [RelayCommand]
    private Task ShareBackupAsync() => RunSafeAsync(
        () => backups.ShareAsync(),
        errorMsg: Localizer.Get("Toolkit_Backup_ActionFailed"),
        context: "share library backup");
}
