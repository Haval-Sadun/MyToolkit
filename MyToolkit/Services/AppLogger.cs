// Keeps Debug.WriteLine in Release builds — [Conditional("DEBUG")] strips it from the published package otherwise.
#define DEBUG
using MyToolkit.Logging;
using MyToolkit.Services.Errors;

namespace MyToolkit.Services;

/// <summary>
/// Rolling file logger: <c>{AppDataDirectory}/logs/app.log</c> (INFO/WARN/ERROR; sizes in <see cref="AppLoggerOptions"/>) plus a persistent
/// <c>errors.log</c> with full error blocks. Writes happen on a background consumer; never throws.
/// </summary>
public partial class AppLogger : IDisposable
{
    private readonly AppLoggerOptions _options;
    private readonly string _logDir;
    private readonly string _appVersion;
    private readonly SizeRotatingFile? _rolling;
    private readonly ErrorLogFile? _errors;
    private readonly ErrorRepeatGuard? _guard;
    private readonly LogWriter? _writer;

#if !MAUI_PLATFORM
    /// <summary>For a subclass that handles every entry itself (a test double): no files are made. The platform builds have a public parameterless constructor instead (<c>AppLogger.Maui.cs</c>).</summary>
    protected AppLogger()
    {
        _options = new AppLoggerOptions();
        _logDir = string.Empty;
        _appVersion = string.Empty;
        SessionId = string.Empty;
    }
#endif

    /// <summary>Logs under <paramref name="logDirectory"/>; <paramref name="os"/> and <paramref name="device"/> go into the session header, <paramref name="options"/> sets sizes and limits (null: the defaults).</summary>
    public AppLogger(string logDirectory, string os, string device, AppLoggerOptions? options = null)
    {
        _options = options ?? new AppLoggerOptions();
        _logDir = logDirectory;
        SessionId = LogSession.NewId();
        _appVersion = AppVersionSource.Current;
        Func<DateTimeOffset> now = () => DateTimeOffset.Now;

        _rolling = new SizeRotatingFile(_logDir, "app", _options.FileBytes, _options.FileCount);
        _errors = new ErrorLogFile(Path.Combine(_logDir, "errors.log"), _options.ErrorFileBytes, _options.ErrorMaxAge, now);
        _guard = new ErrorRepeatGuard(_options.RepeatWindow, now);
        _writer = new LogWriter(_rolling, _errors, new BreadcrumbBuffer(_options.MemoryLines), SessionId, _appVersion, now);

        _writer.PersistentWarnPrefixes = _options.PersistentWarnPrefixes;
        DeleteLegacyFiles();
        _writer.WriteHeader(LogEntryFormatter.FormatSessionHeader(now(), SessionId, _appVersion, os, device));
    }

    public string LogDirectory => _logDir;

    /// <summary>Id shared by every entry of this launch.</summary>
    public string SessionId { get; }

    /// <summary>Path of the persistent error file.</summary>
    public string ErrorLogPath => _errors?.FilePath ?? string.Empty;

    /// <summary>Existing rolling files, oldest first.</summary>
    public IReadOnlyList<string> RollingLogPaths => _rolling?.Files ?? [];

    public virtual void Log(string level, string message)
    {
        try
        {
            System.Diagnostics.Debug.WriteLine(_writer!.WriteLine(level, message));
        }
        catch
        {
            // Logging must never throw.
        }
    }

    /// <summary>Blocks until queued entries are on disk (default 2 s); use before a crash exit or app pause.</summary>
    public bool Flush(TimeSpan? timeout = null) => _writer?.Flush(timeout ?? TimeSpan.FromSeconds(2)) ?? true;

    public void Dispose()
    {
        _writer?.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Logs an informational message (level <c>INFO</c>).</summary>
    public virtual void LogInfo(string message) => Log("INFO", message);

    /// <summary>Logs a warning message (level <c>WARN</c>).</summary>
    public virtual void LogWarning(string message) => Log("WARN", message);

    /// <summary>Routine detail (level <c>DETAIL</c>): kept in memory only, and written with the next error or <see cref="LogWarningWithRecent"/>.</summary>
    public virtual void LogDetail(string message) => Log("DETAIL", message);

    /// <summary>For a problem the user noticed: the warning line, plus a block with the recent lines in errors.log (one per event name per <see cref="AppLoggerOptions.RepeatWindow"/>).</summary>
    public virtual void LogWarningWithRecent(string message)
    {
        Log("WARN", message);
        try
        {
            if (_writer is null || !_guard!.Check($"WARN|{EventName(message)}").Write)
                return;

            _writer.WriteBlock(LogEntryFormatter.FormatWarnBlock(DateTimeOffset.Now, SessionId, _appVersion, message, RecentForBlock()));
        }
        catch
        {
            // Logging must never throw.
        }
    }

    /// <summary>The lines still in memory (DETAIL included), oldest first.</summary>
    public IReadOnlyList<string> RecentLines => _writer?.Breadcrumbs.Snapshot() ?? [];

    private IReadOnlyList<string> RecentForBlock() => [.. RecentLines.TakeLast(_options.LinesPerProblem)];

    /// <summary>Logs an exception: a full block (stack, inner exceptions, recent lines) to errors.log, deduplicated per minute.</summary>
    public virtual void LogException(Exception ex, string context)
    {
        try
        {
            var summary = $"{context}: {ex.GetType().Name}: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[ERROR] {summary}");
            var key = $"{EventName(context)}|{ex.GetType().FullName}|{FirstLine(ex.Message)}";
            var decision = _guard!.Check(key);
            if (!decision.Write)
            {
                _writer!.WriteLine("ERROR", $"(repeat suppressed) {summary}");
                return;
            }

            var block = LogEntryFormatter.FormatErrorBlock(DateTimeOffset.Now, SessionId, _appVersion, context, ex, RecentForBlock(), decision.SuppressedBefore);
            _writer!.WriteError(block, summary);
        }
        catch
        {
            // Logging must never throw.
        }
    }

    // "name key=value ..." contexts differ per occurrence; only the name identifies the failing place.
    private static string EventName(string context)
    {
        var equals = context.IndexOf('=');
        if (equals < 0)
            return context;

        var cut = context.LastIndexOf(' ', equals);
        return cut < 0 ? context : context[..cut];
    }

    private static string FirstLine(string text)
    {
        var end = text.AsSpan().IndexOfAny('\r', '\n');
        return end < 0 ? text : text[..end];
    }

    // Old per-day files (app-yyyyMMdd.log) are replaced by the size-rotated set.
    private void DeleteLegacyFiles()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(_logDir, "app-????????.log"))
                File.Delete(file);
        }
        catch
        {
            // Best effort.
        }
    }
}
