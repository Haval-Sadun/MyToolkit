using MyToolkit.Logging;
using MyToolkit.Services;
using Android.Content;

namespace MyToolkit.Platforms.Android;

/// <summary>Logs the process's memory now and then, and when Android asks apps to trim — so a low-memory kill can be matched to what grew.</summary>
public sealed class AndroidMemoryMonitor : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(3);

    private readonly CancellationTokenSource _cts = new();

    public void Start(AppLogger logger) => _ = RunAsync(logger, _cts.Token);

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    /// <summary>One line: PSS is what the system weighs when it picks a process to kill; native is bitmaps and media buffers.</summary>
    public static void Log(AppLogger logger, string eventName, params (string Key, object? Value)[] extra)
    {
        try
        {
            var info = new global::Android.OS.Debug.MemoryInfo();
            global::Android.OS.Debug.GetMemoryInfo(info);
            var runtime = Java.Lang.Runtime.GetRuntime()!;
            var fields = new List<(string, object?)>(extra)
            {
                ("pss_mb", info.TotalPss / 1024),
                ("java_mb", (runtime.TotalMemory() - runtime.FreeMemory()) / (1024 * 1024)),
                ("native_mb", global::Android.OS.Debug.NativeHeapAllocatedSize / (1024 * 1024)),
                ("managed_mb", GC.GetTotalMemory(false) / (1024 * 1024)),
                ("graphics_mb", Stat(info, "summary.graphics")),
                ("code_mb", Stat(info, "summary.code")),
                ("other_mb", Stat(info, "summary.private-other")),
                ("system_mb", Stat(info, "summary.system")),
            };

            if (Platform.AppContext.GetSystemService(Context.ActivityService) is global::Android.App.ActivityManager manager)
            {
                var system = new global::Android.App.ActivityManager.MemoryInfo();
                manager.GetMemoryInfo(system);
                fields.Add(("device_free_mb", system.AvailMem / (1024 * 1024)));
                fields.Add(("device_low", system.LowMemory));
            }

            logger.LogEvent(eventName, fields.ToArray());
        }
        catch
        {
            // Diagnostics only.
        }
    }

    // The platform reports each summary row in KB as text.
    private static long Stat(global::Android.OS.Debug.MemoryInfo info, string key) => long.TryParse(info.GetMemoryStat(key), out var kb) ? kb / 1024 : -1;

    private static async Task RunAsync(AppLogger logger, CancellationToken token)
    {
        try
        {
            using var timer = new PeriodicTimer(Interval);
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                Log(logger, "memory.sample");
        }
        catch (OperationCanceledException)
        {
            // Process ending.
        }
    }
}
