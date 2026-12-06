using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Threading;

namespace MyToolkit.Backup;

/// <summary>Lets a backup opened from another app, or a scanned beam link (including one that started the app), reach the restore choice once the first page is up.</summary>
public static class BackupIntake
{
    public static async Task AttachAsync(IServiceProvider services)
    {
        await Task.Delay(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        if (services.GetService(typeof(BackupRestoreFlow)) is not BackupRestoreFlow flow)
            return;

        var logger = services.GetService(typeof(AppLogger)) as AppLogger;
        if (services.GetService(typeof(BeamLinkHandler)) is BeamLinkHandler beams)
        {
            IncomingBeam.Attach(async link =>
            {
                try
                {
                    await UiThread.InvokeAsync(() => beams.HandleAsync(link)).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    logger?.LogBestEffortFailure(ex, "start a transfer from a beam link");
                }
            });
        }

        IncomingBackup.Attach(async path =>
        {
            try
            {
                await UiThread.InvokeAsync(() => flow.OfferFileAsync(path)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger?.LogBestEffortFailure(ex, "offer an incoming backup");
            }
        });
    }
}
