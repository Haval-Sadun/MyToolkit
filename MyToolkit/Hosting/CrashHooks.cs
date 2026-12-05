using MyToolkit.Logging;
using MyToolkit.Services;

namespace MyToolkit.Hosting;

/// <summary>Last-resort net so an unlogged crash doesn't vanish without a trace: unhandled exceptions are logged, then flushed before the process goes down; with the crash trail on, they and the exceptions that tend to precede a native crash are marked on it too.</summary>
internal static class CrashHooks
{
    private static int _installed;
    private static int _trailInstalled;

    internal static void Install()
    {
        if (Interlocked.Exchange(ref _installed, 1) != 0)
            return;

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                LogAndFlush(ex, $"app.unhandled source=AppDomain terminating={e.IsTerminating.ToString().ToLowerInvariant()}");
        };

        // Fire-and-forget tasks make this a real path, not a formality.
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            LogAndFlush(e.Exception, "app.unhandled source=TaskScheduler terminating=false");
            e.SetObserved();
        };
    }

    internal static void InstallTrail()
    {
        if (Interlocked.Exchange(ref _trailInstalled, 1) != 0)
            return;

        // The exceptions that tend to come before a native crash go to the breadcrumb trail only (not app.log), so a crash shows its last few.
        var inTrail = false;
        AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
        {
            if (!CrashTrail.Default.Enabled || inTrail)
                return;

            var ex = e.Exception;
            var interesting = ex is System.Runtime.InteropServices.COMException or ObjectDisposedException
                || (ex is InvalidOperationException && ex.StackTrace?.Contains("Microsoft.Maui", StringComparison.Ordinal) == true)
                || (ex is ArgumentException && (ex.Message.Contains("NaN", StringComparison.Ordinal) || ex.Message.Contains("Infinity", StringComparison.Ordinal)));
            if (!interesting)
                return;

            inTrail = true;
            try
            {
                var message = ex.Message.Length > 100 ? ex.Message[..100] : ex.Message;
                CrashTrail.Default.Mark("exception", $"{ex.GetType().Name} 0x{ex.HResult:X8} {message.ReplaceLineEndings(" ")}");
            }
            finally
            {
                inTrail = false;
            }
        };

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                MarkTrail(ex, $"app.unhandled source=AppDomain terminating={e.IsTerminating.ToString().ToLowerInvariant()}");
        };

        TaskScheduler.UnobservedTaskException += (_, e) => MarkTrail(e.Exception, "app.unhandled source=TaskScheduler terminating=false");
    }

    private static void MarkTrail(Exception ex, string context)
    {
        try
        {
            CrashTrail.Default.Mark("unhandled", $"{context} {ex.GetType().Name}: {ex.Message.ReplaceLineEndings(" ")}");
            var logger = ServiceHelper.GetSafe<AppLogger>();
            if (CrashTrail.Default.Path is { } trailPath)
                logger?.LogWarning("trail.last " + string.Join(" | ", CrashTrail.Tail(trailPath, 25)));

            logger?.Flush(TimeSpan.FromSeconds(1));
        }
        catch
        {
            // Nothing left to do inside a crash handler.
        }
    }

    private static void LogAndFlush(Exception ex, string context)
    {
        try
        {
            var logger = ServiceHelper.GetSafe<AppLogger>();
            logger?.LogException(ex, context);
            logger?.Flush(TimeSpan.FromSeconds(1));
        }
        catch
        {
            // Nothing left to do inside a crash handler.
        }
    }
}
