using System.Diagnostics;
using MyToolkit.Logging;
using MyToolkit.Services.Toasts;
using MyToolkit.Threading;

namespace MyToolkit.Services.Updates;

/// <summary>What <see cref="UpdateService"/> needs to know about the app.</summary>
public sealed class UpdateOptions
{
    /// <summary>The GitHub account or organisation that publishes the releases.</summary>
    public required string Owner { get; init; }

    /// <summary>The (public) repository that holds the releases.</summary>
    public required string Repo { get; init; }

    /// <summary>Sent to GitHub, which refuses a request without one. Defaults to the repository name plus "-UpdateChecker".</summary>
    public string? UserAgent { get; init; }

    /// <summary>The installer's file extension. Defaults to ".apk" on Android and ".msi" on Windows.</summary>
    public string? AssetSuffix { get; init; }

    /// <summary>The toast shown while the (tens of MB) installer downloads, given the version; without a word the action looks dead.</summary>
    public Func<string, string>? DownloadingText { get; init; }

    /// <summary>The toast shown on Windows once the installer has started; a function so it follows the language chosen at the time.</summary>
    public Func<string>? InstallerStartedText { get; init; }

    /// <summary>The toast shown on Android once the installer is downloaded and handed to the system.</summary>
    public Func<string>? DownloadedText { get; init; }
}

/// <summary>Self-update for apps that are sideloaded rather than installed from a store (Android APK, Windows MSI): finds a newer GitHub release, downloads its installer with resume, and hands it to the OS. A no-op on iOS and Mac Catalyst, where store rules forbid it. Uses <see cref="AppVersionSource"/> for the running version, so set its override where AppInfo can be stale.</summary>
/// <remarks>On Android the app's manifest needs a FileProvider with the authority <c>{package name}.fileprovider</c> that can share the cache directory, and the permission to request package installs.</remarks>
public sealed class UpdateService(HttpClient http, AppLogger logger, UpdateOptions options)
{
    private const string PendingInstallKey = "update.pending";

    private readonly GithubReleaseChecker _checker = new(http, options.Owner, options.Repo, options.UserAgent ?? $"{options.Repo}-UpdateChecker", logger);
    private readonly ResumableDownloader _downloader = new(http, logger);

    /// <summary>Null when already up to date, the release has no installer for this platform, or the version cannot be read.</summary>
    public async Task<AppUpdate?> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
#if IOS || MACCATALYST
        // App Store rules prohibit self-updating: this only makes sense for the sideloaded Android and Windows builds.
        return null;
#else
        return await _checker.CheckAsync(AppVersionSource.Current, options.AssetSuffix ?? DefaultAssetSuffix, cancellationToken).ConfigureAwait(false);
#endif
    }

    /// <summary>Downloads the installer to a scratch location, then hands it to the OS to run: Android through the system package installer, Windows as a double-click on the .msi would.</summary>
    public async Task DownloadAndInstallAsync(AppUpdate update, CancellationToken cancellationToken = default)
    {
#if !ANDROID && !WINDOWS
        // Unreachable in practice, since CheckForUpdateAsync never returns an update here; explicit rather than a silent no-op.
        throw new PlatformNotSupportedException("Downloading and installing updates is only supported on Android and Windows.");
#else
        var destinationDirectory =
#if ANDROID
            FileSystem.CacheDirectory;
#elif WINDOWS
            Path.GetTempPath();
#endif
        var destination = Path.Combine(destinationDirectory, Path.GetFileName(new Uri(update.DownloadUrl).AbsolutePath));

        var timer = Stopwatch.StartNew();
        await _downloader.DownloadAsync(update.DownloadUrl, destination, cancellationToken).ConfigureAwait(false);
        logger.LogEvent("update.downloaded", ("version", update.Version), ("path", destination), ("size_kb", new FileInfo(destination).Length / 1024), ("ms", timer.ElapsedMilliseconds));

        // GitHub lists a hash for each asset: a download that does not match is never handed to the installer.
        if (update.Sha256 is { } expected)
        {
            await using var file = File.OpenRead(destination);
            var actual = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(file, cancellationToken).ConfigureAwait(false));
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                file.Close();
                File.Delete(destination);
                logger.LogWarningEvent("update.hash_mismatch", ("version", update.Version));
                throw new InvalidDataException("The downloaded installer does not match its published hash.");
            }
        }

        // The installer reports nothing back, so remember what was handed over and check it at the next launch.
        Preferences.Default.Set(PendingInstallKey, update.Version);

#if ANDROID
        await UiThread.InvokeAsync(() =>
        {
            var context = Platform.AppContext;
            var apkUri = AndroidX.Core.Content.FileProvider.GetUriForFile(context, $"{AppInfo.Current.PackageName}.fileprovider", new Java.IO.File(destination));

            var intent = new Android.Content.Intent(Android.Content.Intent.ActionView);
            intent.SetDataAndType(apkUri, "application/vnd.android.package-archive");
            intent.SetFlags(Android.Content.ActivityFlags.NewTask | Android.Content.ActivityFlags.GrantReadUriPermission);
            context.StartActivity(intent);
        });
#elif WINDOWS
        // UseShellExecute launches it exactly as a double-click would, so Windows' own install UI (and its elevation prompt) takes over.
        try
        {
            using var installer = Process.Start(new ProcessStartInfo(destination) { UseShellExecute = true });
            // Null means Windows reused an existing process; the installer reports nothing back.
            logger.LogEvent("update.installer_started", ("version", update.Version), ("pid", installer?.Id));
        }
        catch (Exception ex)
        {
            logger.LogErrorEvent("update.installer_failed", ex, ("version", update.Version), ("path", destination));
            throw;
        }
#endif
#endif
    }

    /// <summary>Download and hand-off with the toasts <see cref="UpdateOptions"/> names (none when it names none).</summary>
    public async Task InstallWithToastsAsync(AppUpdate update, CancellationToken cancellationToken = default)
    {
        if (options.DownloadingText is { } downloading)
            AppToast.Show(downloading(update.Version));

        await DownloadAndInstallAsync(update, cancellationToken).ConfigureAwait(false);
#if WINDOWS
        if (options.InstallerStartedText is { } started)
            AppToast.Show(started());
#else
        if (options.DownloadedText is { } downloaded)
            AppToast.Show(downloaded());
#endif
    }

    private static Version Normalize(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0));

    /// <summary>The version whose installer was started but is not what is running now, or null. Clears the note once that version is running.</summary>
    public string? FindIncompleteInstall()
    {
        var pending = Preferences.Default.Get(PendingInstallKey, "");
        if (pending.Length == 0)
            return null;

        if (!Version.TryParse(pending, out var pendingVersion) || !Version.TryParse(AppVersionSource.Current, out var running) || Normalize(running) >= Normalize(pendingVersion))
        {
            Preferences.Default.Remove(PendingInstallKey);
            return null;
        }

        logger.LogWarningEvent("updates.install_incomplete", ("pending", pending), ("running", AppVersionSource.Current));
        return pending;
    }

#if ANDROID
    private const string DefaultAssetSuffix = ".apk";
#else
    private const string DefaultAssetSuffix = ".msi";
#endif
}
