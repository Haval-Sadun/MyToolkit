using MyToolkit.Services;

namespace MyToolkit.Hosting;

/// <summary>Last-resort net so an unlogged crash doesn't vanish without a trace: unhandled exceptions are logged, then flushed before the process goes down.</summary>
internal static class CrashHooks
{
    private static int _installed;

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
