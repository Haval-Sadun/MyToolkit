using System.Diagnostics;
using MyToolkit.Logging;
using MyToolkit.Services;

namespace MyToolkit.Platforms.Windows;

/// <summary>Logs the process's memory now and then, so growth can be told apart as managed heap or native (images, media, Win2D).</summary>
public sealed class WindowsMemoryMonitor : IDisposable
{
    private const string Sample = "memory.sample";
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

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

    /// <summary>One line: working/private are what Task Manager shows; managed is the GC heap, so the gap is native memory.</summary>
    public static void Log(AppLogger logger, string eventName, params (string Key, object? Value)[] extra)
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            var gc = GC.GetGCMemoryInfo();
            var fields = new List<(string, object?)>(extra)
            {
                ("working_mb", process.WorkingSet64 / (1024 * 1024)),
                ("private_mb", process.PrivateMemorySize64 / (1024 * 1024)),
                ("managed_mb", GC.GetTotalMemory(false) / (1024 * 1024)),
                ("heap_committed_mb", gc.TotalCommittedBytes / (1024 * 1024)),
                ("gen2_collections", GC.CollectionCount(2)),
                ("threads", process.Threads.Count),
                ("handles", process.HandleCount),
            };

            var usedMb = process.WorkingSet64 / (1024 * 1024);
            var unusual = eventName != Sample || usedMb >= _writtenMb + GrowthToWriteMb;
            if (unusual)
                _writtenMb = usedMb;

            logger.LogRoutineEvent(unusual, eventName, fields.ToArray());
        }
        catch
        {
            // Diagnostics only.
        }
    }

    private static async Task RunAsync(AppLogger logger, CancellationToken token)
    {
        try
        {
            Log(logger, Sample);
            using var timer = new PeriodicTimer(Interval);
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                Log(logger, Sample);
        }
        catch (OperationCanceledException)
        {
            // Process ending.
        }
    }
}
