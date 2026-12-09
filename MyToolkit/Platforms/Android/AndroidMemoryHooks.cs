using Android.Content;
using Microsoft.Maui.LifecycleEvents;
using MyToolkit.Services;

namespace MyToolkit.Platforms.Android;

/// <summary>Logs the process's memory every few minutes and on trim or low-memory signals, and collects the GC when running low. Hooked by UseMyToolkit through MAUI's application lifecycle, so the app's MainApplication stays the stock one.</summary>
internal static class AndroidMemoryHooks
{
    // One per process, like the Application itself.
    private static readonly AndroidMemoryMonitor Monitor = new();

    internal static void Attach(ILifecycleBuilder events) => events.AddAndroid(android => android
        .OnApplicationCreate(_ =>
        {
            if (Logger() is { } logger)
                Monitor.Start(logger);
        })
        .OnApplicationTrimMemory((_, level) =>
        {
            if (Logger() is { } logger)
                AndroidMemoryMonitor.Log(logger, "memory.trim", ("level", level.ToString()));

            // Only from "running low" up: lighter signals fire on every backgrounding.
            if (level >= TrimMemory.RunningLow || level == TrimMemory.Complete)
                Collect();
        })
        .OnApplicationLowMemory(_ =>
        {
            if (Logger() is { } logger)
                AndroidMemoryMonitor.Log(logger, "memory.low");

            Collect();
        }));

    private static AppLogger? Logger() => IPlatformApplication.Current?.Services.GetService<AppLogger>();

    private static void Collect() => GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false);
}
