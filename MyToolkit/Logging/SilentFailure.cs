using MyToolkit.Services;

namespace MyToolkit.Logging;

/// <summary>Logs a failure the user is deliberately not told about (a secondary list, a bookkeeping write) as a named event: WARN when the connection is gone, a full errors.log block otherwise.</summary>
public static class SilentFailure
{
    public static void Log(Exception exception, string name, params (string Key, object? Value)[] fields) => ServiceHelper.GetSafe<AppLogger>()?.LogBestEffortFailure(exception, LogEvents.Format(name, fields));
}
