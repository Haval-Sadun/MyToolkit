using System.Data.Common;
using System.Net;
using MyToolkit.Diagnostics;
using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Services.Beam;
using MyToolkit.Storage;

namespace MyToolkit.Backup;

/// <summary>Backs an app's SQLite database and settings up to a zip and prepares a restore from one; the swap itself happens at the next launch (<see cref="ApplyCommittedRestore"/>). An app inherits the MAUI <c>BackupService</c> and overrides what is its own:
/// where the database is, how to open and upgrade it, which settings travel, and (optionally) how to merge a backup into the current data. Every failure is logged with what was being done, why it failed and what it means for the data. Platform-free.</summary>
public abstract class BackupServiceBase(AppLogger logger)
{
    private SqliteBackup? _engine;
    private PreferenceSnapshot? _preferences;

    protected AppLogger Logger => logger;

    /// <summary>The live database file.</summary>
    public abstract string DatabasePath { get; }

    /// <summary>Where files are made for sending and where an imported backup is put before it is checked.</summary>
    protected abstract string CacheDirectory { get; }

    /// <summary>The beam's tag and link scheme. Keep an app's values once shipped: they are the wire format.</summary>
    public abstract BeamProtocol BeamProtocol { get; }

    /// <summary>The settings a backup carries. An explicit list: one-time flags and runtime bookkeeping stay out, and a restore can never write a key that is not named here.</summary>
    protected abstract IReadOnlyList<PreferenceKey> PreferenceKeys { get; }

    protected abstract IPreferenceStore PreferenceStore { get; }

    /// <summary>The schema version this build understands; a backup from a newer one is refused.</summary>
    protected abstract int CurrentSchemaVersion { get; }

    /// <summary>An unopened, never pooled connection to the file at the path; the flag asks for read-only.</summary>
    protected abstract DbConnection OpenConnection(string path, bool readOnly);

    /// <summary>Brings an open read-write connection to <see cref="CurrentSchemaVersion"/>.</summary>
    protected abstract void Upgrade(DbConnection connection);

    /// <summary>Whether the exception means "locked by another process".</summary>
    protected abstract bool IsBusy(DbException exception);

    /// <summary>Closes pooled connections, so the file can be swapped.</summary>
    protected abstract void ClearPools();

    /// <summary>Asks where to save, then writes the file there. False when the user backed out; throws when it could not be saved.</summary>
    protected abstract Task<bool> SaveFileAsync(string zipPath, CancellationToken cancellationToken);

    /// <summary>Asks the user for a backup file; a stream over its content, or null when the user backed out.</summary>
    protected abstract Task<Stream?> PickFileAsync(CancellationToken cancellationToken);

    /// <summary>Hands the file to the system share sheet.</summary>
    protected abstract Task ShareFileAsync(string zipPath, CancellationToken cancellationToken);

    /// <summary>Names the app in the messages of <see cref="InvalidBackupException"/> and in the file name.</summary>
    protected virtual string AppName => AppIdentity.Name;

    protected virtual string AppVersion => AppVersionSource.Current;

    /// <summary>Entry names inside the zip. They stay as an app first shipped them, so older backups keep restoring.</summary>
    protected virtual string DatabaseEntry => "database.sqlite3";

    protected virtual string PrefsEntry => "prefs.json";

    protected virtual string ManifestEntry => "manifest.json";

    protected virtual int FormatVersion => 1;

    /// <summary>True when the app can add a backup to its current data (<see cref="MergeAsync"/>). False offers Replace only.</summary>
    public virtual bool CanMerge => false;

    /// <summary>Adds the checked backup at <paramref name="preparedPath"/> (already upgraded) to the current data, keeping everything here. All or nothing. Override with <see cref="CanMerge"/>.</summary>
    protected virtual Task<BackupMergeResult> MergeAsync(string preparedPath, CancellationToken cancellationToken) => throw new NotSupportedException("This app cannot add a backup to its data.");

    /// <summary>The settings as JSON for a backup. The default snapshots <see cref="PreferenceKeys"/>.</summary>
    protected virtual string ExportPreferences() => Snapshot.Export();

    protected virtual void ImportPreferences(string json) => Snapshot.Import(json);

    /// <summary>Tells the user a queued restore failed at launch (the app shows a toast).</summary>
    protected virtual void NotifyRestoreFailed()
    {
    }

    private PreferenceSnapshot Snapshot => _preferences ??= new PreferenceSnapshot(PreferenceKeys, PreferenceStore);

    private SqliteBackup Engine => _engine ??= new SqliteBackup(new SqliteBackupOptions(OpenConnection, CurrentSchemaVersion, Upgrade, IsBusy, ClearPools, AppName, DatabaseEntry, PrefsEntry, ManifestEntry, FormatVersion));

    /// <summary>Where a backup that arrives from elsewhere (a beam, a link) is put before <see cref="PrepareFileAsync"/> checks it.</summary>
    public string ImportPath => Path.Combine(CacheDirectory, "import-backup.zip");

    private string FilePrefix => $"{AppName}-backup-";

    private string NewZipPath() => Path.Combine(CacheDirectory, $"{FilePrefix}{DateTime.Now:yyyyMMdd-HHmm}.zip");

    /// <summary>Whether the data before the last restore is still kept.</summary>
    public bool HasPreviousData => SqliteBackup.HasPreviousDatabase(DatabasePath);

    /// <summary>Asks where to save, then writes the backup there. False when the user backed out; throws when it could not be made or saved.</summary>
    public async Task<bool> BackUpAsync(CancellationToken cancellationToken = default)
    {
        var zipPath = NewZipPath();
        var prefs = ExportPreferences();
        var stage = "writing the backup file";
        try
        {
            var manifest = await Task.Run(() => Engine.Create(DatabasePath, prefs, AppVersion, zipPath), cancellationToken).ConfigureAwait(false);
            stage = "saving the backup where you chose";
            var saved = await SaveFileAsync(zipPath, cancellationToken).ConfigureAwait(false);
            logger.LogEvent("backup.created", ("schema", manifest.SchemaVersion), ("saved", saved));
            return saved;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogErrorEvent("backup.create_failed", ex, ("stage", stage), ("effect", "no backup was made; your data is unchanged"));
            throw;
        }
        finally
        {
            DeleteQuietly(zipPath);
        }
    }

    /// <summary>Asks for a backup file and checks it. Null when the user backed out; throws <see cref="InvalidBackupException"/> for a file that cannot be used. Nothing changes until <see cref="Commit"/> or <see cref="MergePreparedAsync"/>.</summary>
    public async Task<BackupContents?> PickAndPrepareAsync(CancellationToken cancellationToken = default)
    {
        // Copied first: a picked file's own path is not always readable by path (Android hands out content).
        var local = ImportPath;
        try
        {
            await using var source = await PickFileAsync(cancellationToken).ConfigureAwait(false);
            if (source is null)
                return null;

            await using var target = File.Create(local);
            await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogErrorEvent("backup.prepare_failed", ex, ("stage", "copying the chosen file"), ("effect", "the file was not used; your data is unchanged"));
            DeleteQuietly(local);
            throw;
        }

        return await PrepareFileAsync(local, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks a backup file already on this device and removes it afterwards. Throws <see cref="InvalidBackupException"/> for one that cannot be used.</summary>
    public async Task<BackupContents> PrepareFileAsync(string localZip, CancellationToken cancellationToken = default)
    {
        try
        {
            var contents = await Task.Run(() => Engine.Prepare(localZip, DatabasePath), cancellationToken).ConfigureAwait(false);
            logger.LogEvent("backup.prepared", ("schema", contents.Manifest.SchemaVersion), ("app", contents.Manifest.AppVersion));
            return contents;
        }
        catch (InvalidBackupException ex)
        {
            logger.LogWarningEvent("backup.rejected", ("reason", ex.Message), ("effect", "the file was not used; your data is unchanged"));
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogErrorEvent("backup.prepare_failed", ex, ("stage", "checking the backup"), ("effect", "the file was not used; your data is unchanged"));
            throw;
        }
        finally
        {
            DeleteQuietly(localZip);
        }
    }

    /// <summary>Writes a backup into the cache for sending (shared or beamed) and returns its path. The caller removes it with <see cref="DeleteQuietly"/> when done.</summary>
    public async Task<string> CreateForSendingAsync(CancellationToken cancellationToken = default)
    {
        var zipPath = NewZipPath();
        var prefs = ExportPreferences();
        try
        {
            var manifest = await Task.Run(() => Engine.Create(DatabasePath, prefs, AppVersion, zipPath), cancellationToken).ConfigureAwait(false);
            logger.LogEvent("backup.created_for_sending", ("schema", manifest.SchemaVersion));
            return zipPath;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogErrorEvent("backup.create_failed", ex, ("stage", "writing the backup file"), ("effect", "no backup was made; your data is unchanged"));
            throw;
        }
    }

    /// <summary>Takes a backup from another device that is beaming one: finds it on the network (or goes straight to <paramref name="address"/> when one is typed) and unlocks it with <paramref name="code"/>.
    /// Returns the path of the received file for <see cref="PrepareFileAsync"/>; throws <see cref="BeamException"/>.</summary>
    public async Task<string> ReceiveBeamAsync(string code, string address, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<IPEndPoint> senders = IPEndPoint.TryParse(address.Trim(), out var typed) ? new[] { typed } : await BeamReceiver.FindAsync(BeamProtocol, TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);
        var target = ImportPath;
        BeamException? failure = null;
        foreach (var sender in senders)
        {
            try
            {
                await BeamReceiver.ReceiveAsync(BeamProtocol, sender, code.Trim(), target, null, cancellationToken).ConfigureAwait(false);
                logger.LogEvent("backup.beam_received");
                return target;
            }
            catch (BeamException ex)
            {
                // Another phone beaming nearby does not hide that the right one refused the code.
                if (failure is null || ex.Failure == BeamFailure.WrongCode)
                    failure = ex;
            }
        }

        failure ??= new BeamException(BeamFailure.Unreachable);
        logger.LogWarningEvent("backup.beam_failed", ("reason", failure.Failure.ToString()), ("senders", senders.Count), ("effect", "nothing was received; your data is unchanged"));
        throw failure;
    }

    /// <summary>Downloads a backup from a web address into <see cref="ImportPath"/> and returns that path, for <see cref="PrepareFileAsync"/>. Throws <see cref="HttpRequestException"/> or <see cref="IOException"/> when it cannot be fetched, and <see cref="InvalidBackupException"/> when it is too large.</summary>
    public async Task<string> DownloadAsync(Uri address, CancellationToken cancellationToken = default)
    {
        var target = ImportPath;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > BeamProtocol.MaxBytes)
                throw new InvalidBackupException("The file is larger than a backup can be.", "Toolkit_Backup_LinkFailed");

            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (var file = File.Create(target))
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > BeamProtocol.MaxBytes)
                        throw new InvalidBackupException("The file is larger than a backup can be.", "Toolkit_Backup_LinkFailed");

                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }
            }

            logger.LogEvent("backup.downloaded", ("host", address.Host));
            return target;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            DeleteQuietly(target);
            logger.LogWarningEvent("backup.download_failed", ("host", address.Host), ("reason", ex.GetType().Name), ("effect", "nothing was received; your data is unchanged"));
            throw;
        }
    }

    /// <summary>Hands a fresh backup to the system share sheet. Earlier shared copies are removed first; this one stays until the next share, since the receiving app reads it after the sheet closes.</summary>
    public async Task ShareAsync(CancellationToken cancellationToken = default)
    {
        foreach (var old in Directory.EnumerateFiles(CacheDirectory, $"{FilePrefix}*.zip"))
            DeleteQuietly(old);

        var zipPath = await CreateForSendingAsync(cancellationToken).ConfigureAwait(false);
        await ShareFileAsync(zipPath, cancellationToken).ConfigureAwait(false);
        logger.LogEvent("backup.shared");
    }

    /// <summary>Adds the prepared backup to the current data, keeping everything already here. All or nothing. The prepared file is dropped afterwards, merged or not; a restore already committed is left alone.</summary>
    public async Task<BackupMergeResult> MergePreparedAsync(CancellationToken cancellationToken = default)
    {
        if (!CanMerge)
            throw new NotSupportedException("This app cannot add a backup to its data.");

        try
        {
            Engine.UpgradePrepared(DatabasePath);
            var result = await MergeAsync(SqliteBackup.PreparedPath(DatabasePath), cancellationToken).ConfigureAwait(false);
            logger.LogEvent("backup.merged", ("added", result.Total));
            return result;
        }
        catch (InvalidBackupException ex)
        {
            logger.LogWarningEvent("backup.merge_rejected", ("reason", ex.Message), ("effect", "nothing was added; your data is unchanged"));
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogErrorEvent("backup.merge_failed", ex, ("effect", "nothing was added; the merge is all or nothing and was rolled back"));
            throw;
        }
        finally
        {
            DiscardPrepared();
        }
    }

    /// <summary>Queues the data before the last restore to come back at the next launch.</summary>
    public bool StagePreviousData()
    {
        try
        {
            return SqliteBackup.StagePreviousDatabase(DatabasePath);
        }
        catch (Exception ex)
        {
            logger.LogErrorEvent("backup.stage_previous_failed", ex, ("stage", "copying the kept data into place"), ("effect", "nothing was queued; your data is unchanged"));
            throw;
        }
    }

    /// <summary>The user agreed: the prepared restore, and the settings that came with it, are applied at the next launch — the settings only if the swap itself happens.</summary>
    public void Commit(BackupContents contents) => SqliteBackup.Commit(DatabasePath, contents.PrefsJson);

    /// <summary>Drops the checked copy of an import that was cancelled. A restore that was already committed stays queued.</summary>
    public void DiscardPrepared() => SqliteBackup.DiscardPrepared(DatabasePath);

    /// <summary>First thing at launch, before the database is opened. Never throws: a failed swap leaves the current data as it was and stays queued.</summary>
    public virtual void ApplyCommittedRestore()
    {
        try
        {
            // An import that was never finished (the app was closed on its question) leaves its checked copy behind.
            SqliteBackup.DiscardPrepared(DatabasePath);

            if (!Engine.ApplyStaged(DatabasePath, step => logger.LogWarningEvent("backup.swap_step", ("detail", step))))
                return;

            if (SqliteBackup.TakeStagedPrefs(DatabasePath) is { } prefs)
                ImportPreferences(prefs);

            logger.LogEvent("backup.restored", ("previousDataKept", HasPreviousData));
        }
        catch (Exception ex)
        {
            logger.LogErrorEvent("backup.restore_failed", ex, ("reason", ex.Message), ("effect", "your current data was left as it was; the restore stays queued and is tried again at the next launch"));
            NotifyRestoreFailed();
        }
    }

    public static void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
            // A leftover temp file is harmless.
        }
    }

    /// <summary>The text of a beam failure, as the resource key the app translates.</summary>
    public static string BeamFailureKey(BeamFailure failure) => failure switch
    {
        BeamFailure.WrongCode => "Toolkit_Backup_BeamWrongCode",
        BeamFailure.Damaged => "Toolkit_Backup_BeamDamaged",
        _ => "Toolkit_Backup_BeamNotFound",
    };
}
