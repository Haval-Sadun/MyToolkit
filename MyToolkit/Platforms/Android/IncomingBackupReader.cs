using Android.Content;
using MyToolkit.Backup;
using MyToolkit.Logging;
using MyToolkit.Services;

namespace MyToolkit.Platforms.Android;

/// <summary>Takes a zip another app opened with ZagrosTune (tapped in a messenger or file manager, or shared to it) and offers it as a backup. Whether it is one is checked later, by the same code that checks a picked file.</summary>
public static class IncomingBackupReader
{
    private const string FileName = "incoming-backup.zip";

    /// <summary>Call from the activity's <c>OnCreate</c> and <c>OnNewIntent</c>. <paramref name="beamScheme"/> is the app's beam link scheme.</summary>
    public static void Handle(Context context, Intent? intent, string beamScheme)
    {
        if (intent?.Action == Intent.ActionView && intent.Data is { } beam && beam.Scheme == beamScheme)
        {
            IncomingBeam.Offer(beam.ToString() ?? string.Empty);
            return;
        }

        var uri = UriOf(intent);
        if (uri is null || context.ContentResolver is not { } resolver)
            return;

        // Off the UI thread: the file can be large and the other app slow to hand it over.
        _ = Task.Run(() =>
        {
            try
            {
                var local = Path.Combine(FileSystem.CacheDirectory, FileName);
                using (var source = resolver.OpenInputStream(uri) ?? throw new IOException("The other app gave no data."))
                using (var target = File.Create(local))
                    source.CopyTo(target);

                IncomingBackup.Offer(local);
            }
            catch (Exception ex)
            {
                ServiceHelper.GetSafe<AppLogger>()?.LogBestEffortFailure(ex, "read a backup opened from another app");
            }
        });
    }

    private static global::Android.Net.Uri? UriOf(Intent? intent)
    {
        if (intent is null)
            return null;

        if (intent.Action == Intent.ActionView)
            return intent.Data;

        if (intent.Action != Intent.ActionSend)
            return null;

        return OperatingSystem.IsAndroidVersionAtLeast(33)
            ? intent.GetParcelableExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(global::Android.Net.Uri))) as global::Android.Net.Uri
            : intent.GetParcelableExtra(Intent.ExtraStream) as global::Android.Net.Uri;
    }
}
