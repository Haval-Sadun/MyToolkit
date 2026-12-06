using CommunityToolkit.Maui.Storage;
using MyToolkit.Localization;
using MyToolkit.Services;
using MyToolkit.Services.Toasts;
using MyToolkit.Storage;
using MyToolkit.Threading;

namespace MyToolkit.Backup;

/// <summary>The MAUI half of <see cref="BackupServiceBase"/>: the file picker, the save dialog, the share sheet and the platform's folders and preferences. An app inherits this, overrides what is its own (see the base) and registers it with <c>o.UseBackup&lt;T&gt;()</c>.</summary>
public abstract class BackupService(AppLogger logger) : BackupServiceBase(logger)
{
    // Drive, messengers and some file managers label a zip as one of the other two; the content is checked either way.
    private static readonly FilePickerFileType ZipFiles = new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        [DevicePlatform.Android] = new string[] { "application/zip", "application/x-zip-compressed", "application/octet-stream" },
        [DevicePlatform.WinUI] = new string[] { ".zip" },
        // Apple pickers take type identifiers, not extensions or MIME types; without an entry the picker has nothing to offer.
        [DevicePlatform.iOS] = new string[] { "public.zip-archive", "com.pkware.zip-archive" },
        [DevicePlatform.MacCatalyst] = new string[] { "public.zip-archive", "com.pkware.zip-archive" },
    });

    protected override string CacheDirectory => FileSystem.CacheDirectory;

    protected override IPreferenceStore PreferenceStore { get; } = new MauiPreferenceStore();

    protected override async Task<bool> SaveFileAsync(string zipPath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(zipPath);
        // The save dialog must be shown from the UI thread; iOS shows nothing from the thread the backup was built on.
        var saved = await UiThread.InvokeAsync(() => FileSaver.Default.SaveAsync(Path.GetFileName(zipPath), stream, cancellationToken)).ConfigureAwait(false);

        // Backing out of the picker is not an error; any other failure of the save is.
        if (!saved.IsSuccessful && saved.Exception is { } failure && failure is not (OperationCanceledException or TaskCanceledException))
            throw failure;

        return saved.IsSuccessful;
    }

    protected override async Task<Stream?> PickFileAsync(CancellationToken cancellationToken)
    {
        var file = await UiThread.InvokeAsync(() => FilePicker.Default.PickAsync(new PickOptions { PickerTitle = Localizer.Get("Toolkit_Backup_Choose"), FileTypes = ZipFiles })).ConfigureAwait(false);
        return file is null ? null : await file.OpenReadAsync().ConfigureAwait(false);
    }

    protected override Task ShareFileAsync(string zipPath, CancellationToken cancellationToken) => UiThread.InvokeAsync(() => Share.Default.RequestAsync(new ShareFileRequest { Title = Localizer.Get("Toolkit_Backup_ShareTitle"), File = new ShareFile(zipPath) }));

    protected override void NotifyRestoreFailed() => AppToast.Show(Localizer.Get("Toolkit_Backup_RestoreFailed"));
}
