using System.Collections.Concurrent;

namespace MyToolkit.Storage;

/// <summary>Size-capped disk cache of downloaded or streamed files, one complete file per key, filled as a side effect of something else (a stream proxy, a download) so the same item works offline later.
/// Writes can resume: a partial file is continued from where it ended. An entry only counts as "retained" (listed as cached, evicted last) once the app calls <see cref="Retain"/>: for example, a song listened to nearly to its end, since one skipped early may not be wanted. When the cap is hit, entries the app marked expendable go first, then entries that were not retained, then retained ones; within each, the least used (see <see cref="SetUseCounts"/>) and then the least recently used first.
/// Never throws: a disk problem only means "not cached". Pure (directory passed in), so it is unit-tested. Platform-free.</summary>
public class DiskFileCache
{
    private const string PartSuffix = ".part";

    private readonly string _directory;
    private readonly string _logName;
    private readonly string _retainSuffix;
    private readonly string _defaultExtension;
    private readonly Action<string>? _logWarning;
    /// <summary>Null for a moment while a writer is being opened.</summary>
    private readonly ConcurrentDictionary<string, DiskCacheWriter?> _activeWriters = new();

    /// <summary>Keys (in <see cref="SafeKey"/> form) of complete files, so <see cref="Contains"/> answers without disk access.</summary>
    private readonly ConcurrentDictionary<string, byte> _completeKeys = new();

    /// <summary>Complete entries the app asked to retain.</summary>
    private readonly ConcurrentDictionary<string, byte> _retainedKeys = new();

    /// <summary>Entries retained while their file was still being written; retained once it is committed.</summary>
    private readonly ConcurrentDictionary<string, byte> _retainedWhileWriting = new();
    /// <summary>Keys the app marked as least wanted: evicted before everything else, until used or rewritten.</summary>
    private readonly ConcurrentDictionary<string, byte> _expendableKeys = new();
    /// <summary>How often each entry was used, from the app: among entries of the same kind, the least used is evicted first.</summary>
    private readonly ConcurrentDictionary<string, int> _useCounts = new();
    private readonly object _evictLock = new();
    private long _maxBytes;
    private int _initialized;

    /// <param name="directory">Where the files live; created on first use and again if it is cleared while the app runs.</param>
    /// <param name="maxBytes">The size cap of complete files.</param>
    /// <param name="logWarning">A callback, not AppLogger itself, so a caller needs no logger to test it.</param>
    /// <param name="logName">Prefix of the warnings.</param>
    /// <param name="retainMarkerSuffix">The extension of the empty marker file kept next to a retained entry.</param>
    /// <param name="defaultExtension">The extension of a file written without one.</param>
    public DiskFileCache(string directory, long maxBytes, Action<string>? logWarning = null, string logName = "diskcache", string retainMarkerSuffix = ".retained", string defaultExtension = "bin")
    {
        _directory = directory;
        _maxBytes = maxBytes;
        _logWarning = logWarning;
        _logName = logName;
        _retainSuffix = retainMarkerSuffix;
        _defaultExtension = defaultExtension;
    }

    /// <summary>A commit had to delete files to fit the cap: the cache is full. Raised on whatever thread committed, outside the lock; not for a cap the app lowered itself.</summary>
    public event Action? Full;

    /// <summary>An entry became retained (true: retained and cached) or stopped being retained (false: evicted, removed or deleted). Raised on whatever thread made the change.</summary>
    public event Action<string, bool>? EntryChanged;

    public long MaxBytes => Volatile.Read(ref _maxBytes);

    internal void Warn(string context, Exception ex) => _logWarning?.Invoke($"{_logName}: {context}: {ex.GetType().Name}: {ex.Message}");

    /// <summary>Changes the cap, evicting least-recently-used entries right away if the cache is now over it. Does disk IO.</summary>
    public void SetMaxBytes(long maxBytes)
    {
        EnsureInitialized();
        Volatile.Write(ref _maxBytes, maxBytes);
        List<string> evicted;
        lock (_evictLock)
            evicted = EvictToCap(out _);

        RaiseAll(evicted, cached: false);
    }

    /// <summary>Replaces how often each entry was used for the entries that exist now; an entry cached after this call counts as the most used, so a fresh song is never the first to go. Among entries evicted together, fewer uses go first, then the least recently used.</summary>
    public void SetUseCounts(IReadOnlyDictionary<string, int> counts)
    {
        // Under the eviction lock: an eviction must not see the old counts half-replaced.
        lock (_evictLock)
        {
            _useCounts.Clear();
            foreach (var (key, count) in counts)
                _useCounts[SafeKey(key)] = count;
        }
    }

    /// <summary>Replaces the set of entries to evict first when the cache is over its cap, retained or not. An entry leaves the set when it is read or rewritten.</summary>
    public void SetExpendable(IEnumerable<string> keys)
    {
        lock (_evictLock)
        {
            _expendableKeys.Clear();
            foreach (var key in keys)
                _expendableKeys.TryAdd(SafeKey(key), 0);
        }
    }

    /// <summary>Loads the index now — call off the UI thread at startup, so the first <see cref="Contains"/> from a list row does not scan the folder.</summary>
    public void Initialize() => EnsureInitialized();

    /// <summary>Whether a request is writing <paramref name="key"/> right now. From memory.</summary>
    public bool IsWriting(string key) => _activeWriters.ContainsKey(SafeKey(key));

    /// <summary>The writer appending to <paramref name="key"/>'s partial right now, so another reader can follow it; null when none.</summary>
    public DiskCacheWriter? WriterOf(string key) => _activeWriters.TryGetValue(SafeKey(key), out var writer) ? writer : null;

    /// <summary>Whether <paramref name="key"/> was retained and is cached: what lists and badges show. From memory, never touches disk.</summary>
    public bool IsRetained(string key) => _retainedKeys.ContainsKey(SafeKey(key));

    /// <summary>Whether <paramref name="key"/> is fully cached, retained or not, from memory: never touches disk or waits, so it is safe for every list row.
    /// False until the startup scan finishes (which then raises <see cref="EntryChanged"/> per retained entry); <see cref="IsOnDisk"/> is the check to play by.</summary>
    public bool Contains(string key) => _completeKeys.ContainsKey(SafeKey(key));

    /// <summary>The entry proved worth keeping (a song listened to nearly to its end): it is retained (listed, evicted last). Safe to call while its file is still being written, then it is retained at commit.</summary>
    public void Retain(string key)
    {
        EnsureInitialized();
        var safe = SafeKey(key);
        bool newlyRetained;
        lock (_evictLock)
        {
            if (!_completeKeys.ContainsKey(safe))
            {
                _retainedWhileWriting[safe] = 0;
                return;
            }

            newlyRetained = DoRetain(safe);
        }

        if (newlyRetained)
            Raise(safe, cached: true);
    }

    /// <summary>Caller holds <see cref="_evictLock"/>. True when the entry was not retained before.</summary>
    private bool DoRetain(string safe)
    {
        _retainedWhileWriting.TryRemove(safe, out _);
        if (!_retainedKeys.TryAdd(safe, 0))
            return false;

        try
        {
            File.WriteAllBytes(RetainPath(safe), []);
        }
        catch (Exception ex)
        {
            // Retained for this session; after a restart the entry is just not retained any more.
            Warn($"retain '{safe}'", ex);
        }

        return true;
    }

    /// <summary>True when the entry was retained. Caller holds <see cref="_evictLock"/>.</summary>
    private bool Unretain(string safe)
    {
        var wasRetained = _retainedKeys.TryRemove(safe, out _);
        TryDelete(RetainPath(safe));
        return wasRetained;
    }

    private string RetainPath(string safe) => Path.Combine(_directory, safe + _retainSuffix);

    /// <summary>Replaces a complete file's content, once and under the cache lock: <paramref name="transform"/> gets the file's path and returns the new bytes, or null to leave the file as it is. Does disk IO; a failure leaves the file untouched.</summary>
    public void Rewrite(string key, Func<string, byte[]?> transform)
    {
        EnsureInitialized();
        lock (_evictLock)
        {
            if (FindComplete(key) is not { } path)
                return;

            var temp = path + ".rewriting";
            try
            {
                if (transform(path) is not { } bytes)
                    return;

                File.WriteAllBytes(temp, bytes);
                File.Move(temp, path, overwrite: true);
            }
            catch (Exception ex)
            {
                // The file is still usable as before.
                Warn($"rewrite '{key}'", ex);
                TryDelete(temp);
            }
        }
    }

    /// <summary>Like <see cref="Contains"/>, but confirms the file is still on disk — for deciding what can play offline, not for every list row.</summary>
    public bool IsOnDisk(string key)
    {
        EnsureInitialized();
        if (!Contains(key))
            return false;

        if (FindComplete(key) is not null)
            return true;

        ForgetIfGone(key);
        return false;
    }

    /// <summary>The complete cached file for <paramref name="key"/>, marked as just used; null when not fully cached.</summary>
    public string? TryGet(string key)
    {
        EnsureInitialized();
        var path = FindComplete(key);
        if (path is null)
        {
            ForgetIfGone(key);
            return null;
        }

        _expendableKeys.TryRemove(SafeKey(key), out _);
        try
        {
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            // Recency is best-effort — the file is still perfectly playable.
            Warn($"mark '{key}' as used", ex);
        }

        return path;
    }

    /// <summary>Deleted behind our back (OS cleanup, "Clear storage") — keep the index honest. Re-checked under the lock: a commit may have just landed.</summary>
    private void ForgetIfGone(string key)
    {
        if (!_completeKeys.ContainsKey(SafeKey(key)))
            return;

        var wasRetained = false;
        lock (_evictLock)
        {
            if (FindComplete(key) is null && _completeKeys.TryRemove(SafeKey(key), out _))
                wasRetained = Unretain(SafeKey(key));
        }

        if (wasRetained)
            Raise(SafeKey(key), cached: false);
    }

    /// <summary>Deletes one cached entry and its partial downloads, for example a file the player could not use. Does disk IO.</summary>
    public void Remove(string key)
    {
        EnsureInitialized();
        var removed = false;
        lock (_evictLock)
        {
            if (FindComplete(key) is { } path && TryDelete(path))
            {
                _completeKeys.TryRemove(SafeKey(key), out _);
                removed = Unretain(SafeKey(key));
                try
                {
                    if (!_activeWriters.ContainsKey(SafeKey(key)))
                        DeleteParts(key);
                }
                catch (Exception ex)
                {
                    // The file itself is gone; a leftover partial only wastes space.
                    Warn($"delete partials of '{key}'", ex);
                }
            }
        }

        if (removed)
            Raise(SafeKey(key), cached: false);
    }

    /// <summary>How many entries are fully cached, and their total size. Does disk IO.</summary>
    public (int Entries, long Bytes) GetUsage()
    {
        EnsureInitialized();
        var files = CompleteFiles();
        return (files.Count, files.Sum(f => f.Length));
    }

    /// <summary>Every fully cached entry, retained or not. Does disk IO.</summary>
    public IReadOnlyList<CacheEntry> Entries()
    {
        EnsureInitialized();
        return CompleteFiles().Select(f => new CacheEntry(KeyOf(f.Name), f.Length, f.LastWriteTimeUtc, _retainedKeys.ContainsKey(KeyOf(f.Name)))).ToList();
    }

    /// <summary>Deletes every cached entry that was not retained; retained ones stay. Returns how many went. Does disk IO.</summary>
    public int RemoveUnretained()
    {
        EnsureInitialized();
        var removed = 0;
        lock (_evictLock)
        {
            foreach (var file in CompleteFiles())
            {
                var key = KeyOf(file.Name);
                if (_retainedKeys.ContainsKey(key))
                    continue;

                if (!TryDelete(file.FullName))
                    continue;

                _completeKeys.TryRemove(key, out _);
                removed++;
            }
        }

        // No event: only retained entries are shown in lists, and none of those changed.
        return removed;
    }

    /// <summary>Deletes every cached entry and every partial download not being written right now. Does disk IO.</summary>
    public void Clear()
    {
        EnsureInitialized();
        var removed = new List<string>();
        lock (_evictLock)
        {
            foreach (var file in AllFiles())
            {
                var key = KeyOf(file.Name);
                var isPart = file.Name.EndsWith(PartSuffix, StringComparison.Ordinal);
                if (isPart && _activeWriters.ContainsKey(key))
                    continue;

                if (!TryDelete(file.FullName) || isPart || file.Name.EndsWith(_retainSuffix, StringComparison.Ordinal))
                    continue;

                _completeKeys.TryRemove(key, out _);
                if (_retainedKeys.TryRemove(key, out _))
                    removed.Add(key);
            }

            _retainedWhileWriting.Clear();
        }

        RaiseAll(removed, cached: false);
    }

    /// <summary>How many bytes of a <paramref name="total"/>-byte file are already cached for <paramref name="key"/> — where a resumed write must start.</summary>
    public long PartialLength(string key, long total)
    {
        EnsureInitialized();
        try
        {
            var partPath = PartPath(key, total);
            return File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
        }
        catch (Exception ex)
        {
            Warn($"read partial length of '{key}'", ex);
            return 0;
        }
    }

    /// <summary>Opens the partial file of a <paramref name="total"/>-byte <paramref name="key"/> for reading, also while a writer appends to it; null when there is none.</summary>
    public FileStream? OpenPartial(string key, long total)
    {
        try
        {
            return new FileStream(PartPath(key, total), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Warn($"open partial of '{key}'", ex);
            return null;
        }
    }

    /// <summary>Starts or resumes caching <paramref name="key"/> from byte <paramref name="start"/>. Null when it is
    /// already cached, another request is writing it, or <paramref name="start"/> is not where the partial file ends.</summary>
    /// <param name="extension">The cached file's extension (a container such as "webm"); null or empty uses the default.</param>
    public DiskCacheWriter? TryBeginWrite(string key, string? extension, long total, long start)
    {
        EnsureInitialized();
        if (total <= 0 || FindComplete(key) is not null || !_activeWriters.TryAdd(SafeKey(key), null))
            return null;

        try
        {
            // Recreated every time: the OS or the user may clear the cache folder while the app runs.
            Directory.CreateDirectory(_directory);

            // Resume only the partial of this exact file (same total) — a different format would splice two encodes.
            if (start != 0 && start != PartialLength(key, total))
            {
                _activeWriters.TryRemove(SafeKey(key), out _);
                return null;
            }

            if (start == 0)
                DeleteParts(key);

            // Unbuffered: a follower reading the partial must see every byte counted in Written.
            var stream = new FileStream(PartPath(key, total), start == 0 ? FileMode.Create : FileMode.Append, FileAccess.Write, FileShare.Read, 0, useAsync: true);
            var writer = new DiskCacheWriter(this, key, extension, total, start, stream);
            _activeWriters[SafeKey(key)] = writer;
            return writer;
        }
        catch (Exception ex)
        {
            Warn($"start writing '{key}'", ex);
            _activeWriters.TryRemove(SafeKey(key), out _);
            return null;
        }
    }

    /// <summary>True when the file was committed to the cache.</summary>
    internal bool EndWrite(string key, string? extension, long total, long written)
    {
        var newlyRetained = false;
        var evictedAny = false;
        List<string> evicted;
        try
        {
            if (written != total)
                return false;

            // Move, index and evict as one step: a Clear or eviction in between would leave the index claiming a deleted file.
            lock (_evictLock)
            {
                File.Move(PartPath(key, total), Path.Combine(_directory, FileName(key, extension)), overwrite: true);
                _completeKeys.TryAdd(SafeKey(key), 0);
                _expendableKeys.TryRemove(SafeKey(key), out _);

                // Retained while it was still downloading: it is retained from the start, so the eviction below spares it.
                if (_retainedWhileWriting.ContainsKey(SafeKey(key)))
                    newlyRetained = DoRetain(SafeKey(key));

                evicted = EvictToCap(out evictedAny);
            }
        }
        catch (Exception ex)
        {
            // Caching never fails playback — a file that couldn't be committed is simply not cached.
            Warn($"commit '{key}'", ex);
            return false;
        }
        finally
        {
            _activeWriters.TryRemove(SafeKey(key), out _);
        }

        // Raised outside the lock: a subscriber that waits on the UI thread must not be able to deadlock the cache.
        if (newlyRetained)
            Raise(SafeKey(key), cached: true);

        RaiseAll(evicted, cached: false);
        if (evictedAny)
            RaiseFull();

        return _completeKeys.ContainsKey(SafeKey(key));
    }

    /// <summary>Deletes complete files until the cache fits its cap: expendable entries first, then entries that were not retained, then retained ones; within each, least used then least recently used first.
    /// Returns the evicted keys that were retained (the only ones a list showed). Caller holds <see cref="_evictLock"/>.</summary>
    private List<string> EvictToCap(out bool any)
    {
        any = false;
        var evicted = new List<string>();
        var files = CompleteFiles().OrderBy(f => _expendableKeys.ContainsKey(KeyOf(f.Name)) ? 0 : _retainedKeys.ContainsKey(KeyOf(f.Name)) ? 2 : 1).ThenBy(f => _useCounts.TryGetValue(KeyOf(f.Name), out var uses) ? uses : int.MaxValue).ThenBy(f => f.LastWriteTimeUtc).ToList();
        var size = files.Sum(f => f.Length);
        var maxBytes = MaxBytes;
        foreach (var file in files)
        {
            if (size <= maxBytes)
                break;

            var length = file.Length;
            if (!TryDelete(file.FullName))
                continue;

            size -= length;
            any = true;
            _completeKeys.TryRemove(KeyOf(file.Name), out _);
            if (Unretain(KeyOf(file.Name)))
                evicted.Add(KeyOf(file.Name));
        }

        return evicted;
    }

    private void RaiseAll(List<string> keys, bool cached)
    {
        foreach (var key in keys)
            Raise(key, cached);
    }

    private List<FileInfo> CompleteFiles() => AllFiles().Where(f => !IsSidecar(f.Name)).ToList();

    private bool IsSidecar(string name) => name.EndsWith(PartSuffix, StringComparison.Ordinal) || name.EndsWith(_retainSuffix, StringComparison.Ordinal) || name.EndsWith(".rewriting", StringComparison.Ordinal) || name.EndsWith(".flattening", StringComparison.Ordinal);

    private FileInfo[] AllFiles()
    {
        try
        {
            return new DirectoryInfo(_directory).GetFiles();
        }
        catch (DirectoryNotFoundException)
        {
            // Folder cleared while the app runs — simply nothing cached; the next write recreates it.
            return [];
        }
        catch (Exception ex)
        {
            Warn("list files", ex);
            return [];
        }
    }

    private void EnsureInitialized()
    {
        if (Volatile.Read(ref _initialized) == 1)
            return;

        var found = new List<string>();
        var markers = new List<string>();
        lock (_evictLock)
        {
            if (_initialized == 1)
                return;

            try
            {
                Directory.CreateDirectory(_directory);
            }
            catch (Exception ex)
            {
                // Best-effort — writes recreate the folder, reads treat a missing one as "not cached".
                Warn("initialize", ex);
            }

            foreach (var file in AllFiles())
            {
                // Partials from an earlier session cannot be resumed safely: the source may have changed since.
                if (file.Name.EndsWith(PartSuffix, StringComparison.Ordinal))
                    TryDelete(file.FullName);
                else if (file.Name.EndsWith(_retainSuffix, StringComparison.Ordinal))
                    markers.Add(KeyOf(file.Name));
                else
                    _completeKeys.TryAdd(KeyOf(file.Name), 0);
            }

            // A marker without its file (deleted behind our back) is just litter.
            foreach (var key in markers)
            {
                if (!_completeKeys.ContainsKey(key))
                    TryDelete(RetainPath(key));
                else if (_retainedKeys.TryAdd(key, 0))
                    found.Add(key);
            }

            Volatile.Write(ref _initialized, 1);
        }

        // Rows built during the scan read "not cached": announcing each retained entry lets them catch up.
        RaiseAll(found, cached: true);
    }

    private void RaiseFull()
    {
        try
        {
            Full?.Invoke();
        }
        catch (Exception ex)
        {
            // A subscriber's bug must not break caching.
            Warn("notify full cache", ex);
        }
    }

    private void Raise(string key, bool cached)
    {
        try
        {
            EntryChanged?.Invoke(key, cached);
        }
        catch (Exception ex)
        {
            // A subscriber's bug must not break caching.
            Warn($"notify change of '{key}'", ex);
        }
    }

    private string? FindComplete(string key)
    {
        try
        {
            return Directory.EnumerateFiles(_directory, SafeKey(key) + ".*").FirstOrDefault(path => !IsSidecar(path));
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Warn($"look up '{key}'", ex);
            return null;
        }
    }

    private void DeleteParts(string key)
    {
        foreach (var part in Directory.EnumerateFiles(_directory, SafeKey(key) + ".*" + PartSuffix))
            TryDelete(part);
    }

    /// <summary>False when the file couldn't be deleted (locked, or not ours) — a later write or clear retries it.</summary>
    private bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception ex)
        {
            Warn($"delete '{Path.GetFileName(path)}'", ex);
            return false;
        }
    }

    private string PartPath(string key, long total) => Path.Combine(_directory, $"{SafeKey(key)}.{total}{PartSuffix}");

    private string FileName(string key, string? extension) => $"{SafeKey(key)}.{(string.IsNullOrEmpty(extension) ? _defaultExtension : extension)}";

    /// <summary>The key part of "key.webm" or "key.12345.part": a safe key never contains a dot.</summary>
    private static string KeyOf(string fileName) => fileName.IndexOf('.') is var dot and >= 0 ? fileName[..dot] : fileName;

    // Ids such as video ids are already filename-safe; this only guards against an unexpected key shape.
    private static string SafeKey(string key) => string.Concat(key.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
}

/// <summary>One complete cached file: its key, size, when it was last used, and whether it is retained.</summary>
public readonly record struct CacheEntry(string Key, long Bytes, DateTime LastUsedUtc, bool IsRetained);

/// <summary>Appends one request's bytes to a partial cache file; commits it once the whole file is written.</summary>
public sealed class DiskCacheWriter : IDisposable
{
    private readonly DiskFileCache _cache;
    private readonly string _key;
    private readonly string? _extension;
    private readonly long _total;
    private readonly FileStream _stream;
    private volatile bool _failed;
    private volatile bool _disposed;
    private int _disposing;
    private long _written;

    /// <summary>Completed (and replaced) on every append and at the end, so followers wait without polling.</summary>
    private TaskCompletionSource _progress = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal DiskCacheWriter(DiskFileCache cache, string key, string? extension, long total, long written, FileStream stream)
    {
        _cache = cache;
        _key = key;
        _extension = extension;
        _total = total;
        _written = written;
        _stream = stream;
    }

    /// <summary>Bytes in the partial file so far; every one of them is readable through <see cref="DiskFileCache.OpenPartial"/>.</summary>
    public long Written => Interlocked.Read(ref _written);

    /// <summary>The length of the complete file.</summary>
    public long Total => _total;

    /// <summary>Disposed or failed: <see cref="Written"/> grows no more.</summary>
    public bool Ended => _disposed || _failed;

    /// <summary>Set by <see cref="Dispose"/>: whether the complete file actually landed in the cache.</summary>
    public bool Committed { get; private set; }

    /// <summary>Waits until more than <paramref name="written"/> bytes are written or the writer ended. False when <paramref name="timeout"/> passed first.</summary>
    public async Task<bool> WaitForMoreAsync(long written, TimeSpan timeout, CancellationToken cancellationToken)
    {
        // Taken before the check, so an append in between is not missed.
        var signal = Volatile.Read(ref _progress).Task;
        if (Written > written || Ended)
            return true;

        try
        {
            await signal.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private void Signal() => Interlocked.Exchange(ref _progress, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();

    /// <summary>Never throws: a disk problem only stops caching, never the work feeding it.</summary>
    public async Task AppendAsync(ReadOnlyMemory<byte> bytes)
    {
        if (_failed || Volatile.Read(ref _disposing) != 0)
            return;

        try
        {
            await _stream.WriteAsync(bytes).ConfigureAwait(false);
            Interlocked.Add(ref _written, bytes.Length);
        }
        catch (Exception ex)
        {
            // Logged once: after this the writer only skips, so a full disk can't flood the log.
            _failed = true;
            _cache.Warn($"write '{_key}' at byte {Written}", ex);
        }

        Signal();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposing, 1) != 0)
            return;

        try
        {
            _stream.Dispose();
        }
        catch (Exception ex)
        {
            _failed = true;
            _cache.Warn($"flush '{_key}'", ex);
        }

        Committed = _cache.EndWrite(_key, _extension, _total, _failed ? -1 : Written);

        // Ended only after the commit, so a follower that sees it finds the file where it now is.
        _disposed = true;
        Signal();
    }
}
