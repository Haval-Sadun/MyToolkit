using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

using MyToolkit.Services;

namespace MyToolkit.Logging;

/// <summary>Logging rules for best-effort work (lyrics, the similar-songs shelf, prefetching) — things whose failure is normal when the connection is gone.</summary>
/// <remarks>Found on a real device: offline, each of these wrote a multi-kilobyte ERROR stack trace, which buried the errors that matter.</remarks>
public static partial class LogEvents
{
    /// <summary>True for a lost or unusable connection — no network, a DNS failure, a refused socket, a timeout — anywhere in the exception chain,
    /// so a failure that was wrapped on its way up (e.g. "could not resolve after 5 attempts") still counts.</summary>
    public static bool IsNetworkFailure(Exception? exception)
    {
        for (var ex = exception; ex is not null; ex = ex.InnerException)
        {
            if (ex is HttpRequestException or SocketException or TimeoutException)
                return true;
        }

        return false;
    }

    /// <summary>One WARN line for a lost connection; anything else keeps its full trace, because that one is a real bug.</summary>
    public static void LogBestEffortFailure(this AppLogger logger, Exception exception, string context)
    {
        if (!IsNetworkFailure(exception))
        {
            logger.LogException(exception, context);
            return;
        }

        logger.LogWarning($"{context}: network unavailable ({Describe(exception)})");
    }

    /// <summary>One greppable line: <c>name key=value key="value with spaces"</c>. Fields keep their order; null prints as <c>-</c>. A <c>key</c> that is a file path is masked by <see cref="SafeSource"/>.</summary>
    public static string Format(string name, params (string Key, object? Value)[] fields)
    {
        var line = new StringBuilder(name);
        foreach (var (key, value) in fields)
            line.Append(' ').Append(key).Append('=').Append(FormatValue(key == "key" && value is string id ? SafeSource(id) : value));

        return line.ToString();
    }

    /// <summary>Logs a named event at INFO. Events about one play carry the engine's <c>attempt</c> id, so a whole attempt can be followed with one search.</summary>
    public static void LogEvent(this AppLogger logger, string name, params (string Key, object? Value)[] fields) => logger.LogInfo(Format(name, fields));

    /// <summary>Logs a routine event at DETAIL: in memory only, written with the next problem.</summary>
    public static void LogDetailEvent(this AppLogger logger, string name, params (string Key, object? Value)[] fields) => logger.LogDetail(Format(name, fields));

    /// <summary>An event that is routine unless <paramref name="unusual"/> (slow, failed): INFO then, DETAIL otherwise.</summary>
    public static void LogRoutineEvent(this AppLogger logger, bool unusual, string name, params (string Key, object? Value)[] fields)
    {
        if (unusual)
            logger.LogEvent(name, fields);
        else
            logger.LogDetailEvent(name, fields);
    }

    /// <summary>A warning about something the user noticed: also saves the recent lines to errors.log.</summary>
    public static void LogWarningEventWithRecent(this AppLogger logger, string name, params (string Key, object? Value)[] fields) => logger.LogWarningWithRecent(Format(name, fields));

    public static void LogWarningEvent(this AppLogger logger, string name, params (string Key, object? Value)[] fields) => logger.LogWarning(Format(name, fields));

    /// <summary>Logs a named event at ERROR with the full stack trace and breadcrumbs (errors.log).</summary>
    public static void LogErrorEvent(this AppLogger logger, string name, Exception ex, params (string Key, object? Value)[] fields) => logger.LogException(ex, Format(name, fields));

    /// <summary>One-line <c>Type: message</c> of the innermost exception, with URLs reduced to their host (signed stream URLs carry tokens). No stack — for WARN lines.</summary>
    public static string Describe(Exception exception)
    {
        var inner = Innermost(exception);
        var message = inner.Message;
        var end = message.AsSpan().IndexOfAny('\r', '\n');
        if (end >= 0)
            message = message[..end];

        return $"{inner.GetType().Name}: {UrlPattern().Replace(message, "$1/...")}";
    }

    [GeneratedRegex(@"https?://([^/\s""'?]+)[^\s""']*")]
    private static partial Regex UrlPattern();

    /// <summary>What is safe to log for a stream source: a URL shrinks to <c>host:port</c> (signed URLs carry tokens and IPs), a file path to <c>file-{id}.ext</c> (names tell what the user listens to; the id is stable within one run). Anything else, such as a song id or a content:// address, stays.</summary>
    public static string SafeSource(string? source)
    {
        if (string.IsNullOrEmpty(source))
            return "-";

        // Before the Uri check: a file path is an absolute Uri too.
        if (Path.IsPathRooted(source))
            return $"file-{(uint)source.GetHashCode():x8}{Path.GetExtension(source)}";

        return Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? $"{uri.Host}:{uri.Port}" : source;
    }

    private static string FormatValue(object? value)
    {
        var text = value switch
        {
            null => "-",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "-",
        };

        // Quoted when a plain split on spaces would break it.
        if (text.Length == 0 || text.AsSpan().IndexOfAny(" \t\r\n\"=") >= 0)
            return '"' + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ") + '"';

        return text;
    }

    private static Exception Innermost(Exception exception)
    {
        while (exception.InnerException is { } inner)
            exception = inner;

        return exception;
    }
}
