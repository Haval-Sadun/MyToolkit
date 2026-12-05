using System.Diagnostics;
using MyToolkit.Logging;
using MyToolkit.Services;

namespace MyToolkit.Threading;

/// <summary>Notices when the UI thread stops answering: a probe posted to it every half second that comes back late is logged, with whether a debugger was attached (a debugger pausing the process on every exception looks the same to the user).</summary>
/// <remarks>App-lifetime singleton; the timer is disposed with the container.</remarks>
public sealed class UiWatchdog(AppLogger logger) : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);
    private const long StallMs = 1000;

    private Timer? _timer;
    private long _probeSentAt;
    private int _probeOutstanding;
    private int _stallReported;
    private volatile bool _paused;

    /// <summary>Starts watching; call once the window exists.</summary>
    public void Start() => _timer ??= new Timer(_ => Tick(), null, Interval, Interval);

    /// <summary>The app is in the background, where the system may legitimately stop its UI thread.</summary>
    public void Pause() => _paused = true;

    public void Resume()
    {
        Interlocked.Exchange(ref _probeOutstanding, 0);
        Interlocked.Exchange(ref _stallReported, 0);
        _paused = false;
    }

    public void Dispose() => _timer?.Dispose();

    private void Tick()
    {
        if (_paused)
            return;

        if (Interlocked.CompareExchange(ref _probeOutstanding, 1, 0) == 0)
        {
            Volatile.Write(ref _probeSentAt, Stopwatch.GetTimestamp());
            UiThread.Post(OnProbeReached);
            return;
        }

        var waited = (long)Stopwatch.GetElapsedTime(Volatile.Read(ref _probeSentAt)).TotalMilliseconds;
        if (waited >= StallMs && Interlocked.Exchange(ref _stallReported, 1) == 0)
            logger.LogWarningEvent("ui.frozen", ("waited_ms", waited), ("debugger", Debugger.IsAttached));
    }

    private void OnProbeReached()
    {
        var waited = (long)Stopwatch.GetElapsedTime(Volatile.Read(ref _probeSentAt)).TotalMilliseconds;
        if (Interlocked.Exchange(ref _stallReported, 0) == 1)
            logger.LogWarningEvent("ui.unfrozen", ("after_ms", waited), ("debugger", Debugger.IsAttached));

        Interlocked.Exchange(ref _probeOutstanding, 0);
    }
}
