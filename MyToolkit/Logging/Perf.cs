using System.Diagnostics;
using MyToolkit.Services;

namespace MyToolkit.Logging;

/// <summary>Cheap timings for the log: a step that took at least <see cref="ThresholdMs"/> writes one <c>perf.name ms=…</c> line, so a slow run can be sent back as numbers. Quieter than the threshold: nothing.</summary>
public static class Perf
{
    /// <summary>Steps faster than this are not logged.</summary>
    public const double ThresholdMs = 150;

    private static readonly List<(string Name, int Ms)> Milestones = [];
    private static volatile bool _launchDone;

    public static long Start() => Stopwatch.GetTimestamp();

    /// <summary>Notes how long the process has been up at a launch step; <see cref="FlushLaunch"/> writes them as one line (the logger does not exist yet at the first steps).</summary>
    public static void Milestone(string name)
    {
        // iOS has no process start time.
        if (_launchDone || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst())
            return;

        var up = (int)(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
        lock (Milestones)
            Milestones.Add((name, up));
    }

    /// <summary>One <c>startup.timeline</c> line with every milestone so far, whatever their speed; nothing when already written.</summary>
    public static void FlushLaunch()
    {
        _launchDone = true;
        (string Name, int Ms)[] steps;
        lock (Milestones)
        {
            steps = [.. Milestones];
            Milestones.Clear();
        }

        if (steps.Length == 0)
            return;

        ServiceHelper.GetSafe<AppLogger>()?.LogEvent("startup.timeline", steps.Select(s => (s.Name + "_ms", (object?)s.Ms)).ToArray());
    }

    /// <summary>Logs <c>perf.{name}</c> with the milliseconds since <paramref name="started"/> (from <see cref="Start"/>) when it is over the threshold; <paramref name="detail"/> says which page or list.</summary>
    public static void Stop(string name, long started, string? detail = null) => Log(name, Stopwatch.GetElapsedTime(started).TotalMilliseconds, detail);

    /// <param name="minMs">Overrides the threshold for a step that is cheap on its own (one card) but adds up.</param>
    public static void Log(string name, double ms, string? detail = null, double minMs = ThresholdMs)
    {
        if (ms < minMs)
            return;

        ServiceHelper.GetSafe<AppLogger>()?.LogEvent("perf." + name, ("ms", (int)ms), ("what", detail ?? string.Empty), ("debugger", Debugger.IsAttached));
    }
}
