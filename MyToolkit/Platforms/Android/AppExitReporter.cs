using System.Runtime.Versioning;
using Android.App;
using Android.Content;
using Android.OS;
using MyToolkit.Logging;
using MyToolkit.Services;

namespace MyToolkit.Platforms.Android;

/// <summary>Logs why Android ended the previous process (crash, ANR, low memory, ...) — the one thing a dead process can't log itself.</summary>
public static class AppExitReporter
{
    private const string LastReportedKey = "exit_reasons_last_ts";

    // ApplicationExitInfo.REASON_* values: SIGNALED, LOW_MEMORY, CRASH, CRASH_NATIVE, ANR, INITIALIZATION_FAILURE, EXCESSIVE_RESOURCE_USAGE, DEPENDENCY_DIED.
    private static readonly string[] ReasonNames = ["UNKNOWN", "EXIT_SELF", "SIGNALED", "LOW_MEMORY", "CRASH", "CRASH_NATIVE", "ANR", "INITIALIZATION_FAILURE", "PERMISSION_CHANGE", "EXCESSIVE_RESOURCE_USAGE", "USER_REQUESTED", "USER_STOPPED", "DEPENDENCY_DIED", "OTHER", "FREEZER", "PACKAGE_STATE_CHANGE", "PACKAGE_UPDATED"];
    private static readonly HashSet<int> AbnormalReasons = [2, 3, 4, 5, 6, 7, 9, 12];

    /// <summary>API 30+ only. Logs each exit newer than the last reported one; never throws.</summary>
    public static void Report(AppLogger logger)
    {
        try
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(30))
                return;

            ReportExits(logger);
        }
        catch
        {
            // Diagnostics only — never block startup.
        }
    }

    // The guard above does not reach into lambdas, so the API 30 part is its own method.
    [SupportedOSPlatform("android30.0")]
    private static void ReportExits(AppLogger logger)
    {
        if (Platform.AppContext.GetSystemService(Context.ActivityService) is not ActivityManager manager)
            return;

        var lastReported = Preferences.Default.Get(LastReportedKey, 0L);
        var newest = lastReported;
        var exits = manager.GetHistoricalProcessExitReasons(null, 0, 5);
        if (exits is null)
            return;

        foreach (var exit in exits.Where(e => e.Timestamp > lastReported).OrderBy(e => e.Timestamp))
        {
            newest = Math.Max(newest, exit.Timestamp);
            var code = (int)exit.Reason;
            var reason = code >= 0 && code < ReasonNames.Length ? ReasonNames[code] : $"CODE_{code}";
            var fields = new (string, object?)[]
            {
                ("reason", reason),
                ("status", exit.Status),
                ("importance", exit.Importance.ToString()),
                ("rss_mb", exit.Rss / 1024),
                ("at", DateTimeOffset.FromUnixTimeMilliseconds(exit.Timestamp).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")),
                ("description", exit.Description),
            };

            if (AbnormalReasons.Contains((int)exit.Reason))
                logger.LogWarningEvent("app.exit", fields);
            else
                logger.LogEvent("app.exit", fields);
        }

        if (newest != lastReported)
            Preferences.Default.Set(LastReportedKey, newest);
    }
}
