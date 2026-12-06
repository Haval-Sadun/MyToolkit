using MyToolkit.Localization;
using MyToolkit.Services.Beam;
using MyToolkit.Services.Popups;
using MyToolkit.Services.Toasts;

namespace MyToolkit.Backup;

/// <summary>Starts a transfer from a beam link opened outside the app: finds the sending phone, takes the backup, then goes on to the add-or-replace choice.</summary>
public sealed class BeamLinkHandler(BackupService backups, BackupRestoreFlow flow, IPopupPresenter popups)
{
    public async Task HandleAsync(string link)
    {
        var title = Localizer.Get("Toolkit_Backup_Row_BeamReceive");
        if (!BeamLink.TryParse(backups.BeamProtocol, link, out var endpoint, out var code))
        {
            await popups.AlertAsync(Localizer.Get("Toolkit_Backup_BeamNotACode"), title);
            return;
        }

        AppToast.Show(Localizer.Get("Toolkit_Backup_BeamSearching"));
        try
        {
            var received = await backups.ReceiveBeamAsync(code, endpoint.ToString());
            await flow.OfferFileAsync(received);
        }
        catch (BeamException ex)
        {
            await popups.AlertAsync(Localizer.Get(BackupServiceBase.BeamFailureKey(ex.Failure)), title);
        }
    }
}
