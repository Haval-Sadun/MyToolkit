using MyToolkit.Logging;
using MyToolkit.Services;
using Android.Content;

namespace MyToolkit.Platforms.Android;

/// <summary>Logs the process's memory now and then, and when Android asks apps to trim — so a low-memory kill can be matched to what grew.</summary>
public sealed class AndroidMemoryMonitor : IDisposable
{
    private const string Sample = "memory.sample";
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(3);

    // Growth is written: after a kill, what was only in memory is gone.
    private const long GrowthToWriteMb = 50;
    private static long _writtenMb;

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
                ("grefs", Java.Interop.JniEnvironment.Runtime.GlobalReferenceCount),
                ("pss_mb", info.TotalPss / 1024),
                ("java_mb", (runtime.TotalMemory() - runtime.FreeMemory()) / (1024 * 1024)),
                ("native_mb", global::Android.OS.Debug.NativeHeapAllocatedSize / (1024 * 1024)),
                ("managed_mb", GC.GetTotalMemory(false) / (1024 * 1024)),
                ("graphics_mb", Stat(info, "summary.graphics")),
                ("code_mb", Stat(info, "summary.code")),
                ("other_mb", Stat(info, "summary.private-other")),
                ("system_mb", Stat(info, "summary.system")),
            };

            LogTopPeers(logger);

            var low = false;
            if (Platform.AppContext.GetSystemService(Context.ActivityService) is global::Android.App.ActivityManager manager)
            {
                var system = new global::Android.App.ActivityManager.MemoryInfo();
                manager.GetMemoryInfo(system);
                fields.Add(("device_free_mb", system.AvailMem / (1024 * 1024)));
                low = system.LowMemory;
                fields.Add(("device_low", low));
            }

            var usedMb = info.TotalPss / 1024;
            var unusual = eventName != Sample || usedMb >= _writtenMb + GrowthToWriteMb || low;
            if (unusual)
                _writtenMb = usedMb;

            logger.LogRoutineEvent(unusual, eventName, fields.ToArray());
        }
        catch
        {
            // Diagnostics only.
        }
    }

    // The platform reports each summary row in KB as text.
    private static long Stat(global::Android.OS.Debug.MemoryInfo info, string key) => long.TryParse(info.GetMemoryStat(key), out var kb) ? kb / 1024 : -1;

    // Every native view costs about five Java references and the runtime frees them only in a collection that stops the UI for about 140 ms per thousand; left alone the count hits Android's 51,200 limit and the app freezes for seconds. So collect early, in a quiet moment.
    // The threshold rides above what the last collection could not free (live views): at a steady 6k it must not fire every few seconds, each pass stalls playback starts and taps.
    // On screen it waits much longer: each pass froze the app for about 0.4 s. In the background nobody sees it.
    private const int CollectInBackground = 9000;
    private const int CollectWhenQuiet = 20000;
    private const int CollectAnyway = 32000;
    private const int Headroom = 4000;
    private const long QuietMs = 1500;

    private static async Task GovernAsync(PeriodicTimer timer, AppLogger logger, CancellationToken token)
    {
        var lastCollect = 0L;
        var floor = 0;
        try
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                var now = System.Environment.TickCount64;
                var count = Java.Interop.JniEnvironment.Runtime.GlobalReferenceCount;
                var quiet = now - ToolkitActivity.LastTouchTick >= QuietMs;
                var onScreen = ToolkitActivity.IsOnScreen;
                var threshold = Math.Max(onScreen ? CollectWhenQuiet : CollectInBackground, floor);
                if (now - lastCollect < 10_000 || count < threshold || (onScreen && !quiet && count < CollectAnyway))
                    continue;

                lastCollect = now;
                var before = count;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                // The references are released only once Java collects the peers the .NET collection just let go.
                Java.Lang.Runtime.GetRuntime()?.Gc();
                await Task.Delay(1500, token).ConfigureAwait(false);
                var after = Java.Interop.JniEnvironment.Runtime.GlobalReferenceCount;
                floor = after + Headroom;
                logger.LogEvent("memory.gref_collect", ("before", before), ("after", after), ("ms", System.Environment.TickCount64 - now));
            }
        }
        catch (OperationCanceledException)
        {
            // Process ending.
        }
    }

    // Which Java peers pile up while the reference count is high: the types to fix.
    private static void LogTopPeers(AppLogger logger)
    {
        if (Java.Interop.JniEnvironment.Runtime.GlobalReferenceCount < 12000)
            return;

        try
        {
            var top = Java.Interop.JniRuntime.CurrentRuntime.ValueManager.GetSurfacedPeers()
                .Select(p => p.SurfacedPeer.TryGetTarget(out var peer) ? peer.GetType().Name : "dead")
                .GroupBy(n => n)
                .OrderByDescending(g => g.Count())
                .Take(10)
                .Select(g => $"{g.Key}={g.Count()}");
            logger.Log("INFO", "memory.peers " + string.Join(" ", top));
        }
        catch (Exception ex)
        {
            logger.Log("INFO", "memory.peers_failed " + ex.GetType().Name);
        }
    }

    private static async Task RunAsync(AppLogger logger, CancellationToken token)
    {
        try
        {
            using var timer = new PeriodicTimer(Interval);
            using var governor = new PeriodicTimer(TimeSpan.FromSeconds(3));
            _ = GovernAsync(governor, logger, token);
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                Log(logger, Sample);
        }
        catch (OperationCanceledException)
        {
            // Process ending.
        }
    }
}
