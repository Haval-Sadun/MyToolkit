using MyToolkit.Logging;

namespace MyToolkit.Services.Concurrency;

/// <summary>One load at a time for a screen or a list: starting a new one cancels the one running, and an answer that arrives after it was superseded (or cancelled, or the owner is gone) is thrown away, so a stale result never lands in what is on screen now.</summary>
/// <remarks>Platform-free. The result is applied on the context the load was started from (the UI thread for a view-model).</remarks>
public sealed class CancellableLoad : IDisposable
{
    private readonly Action<bool>? _loadingChanged;
    private readonly Action<double>? _completed;
    private CancellationTokenSource? _cts;
    private int _generation;

    /// <param name="loadingChanged">Told when a load starts (true) and when the current one ends or is cancelled (false): bind a skeleton or a busy ring to it.</param>
    /// <param name="completed">Told how many milliseconds a load took, when the current one ended with an answer or a failure (not when superseded or cancelled): feeds a timing log.</param>
    public CancellableLoad(Action<bool>? loadingChanged = null, Action<double>? completed = null)
    {
        _loadingChanged = loadingChanged;
        _completed = completed;
    }

    public bool IsLoading { get; private set; }

    /// <summary>Starts a load without waiting for it.</summary>
    public void Start<T>(Func<CancellationToken, Task<T>> fetch, Action<T> apply, Action<Exception>? failed = null) => _ = StartAsync(fetch, apply, failed);

    /// <summary>Runs the load; completes when it ended, was superseded or was cancelled. A failure of the current load goes to <paramref name="failed"/>; a cancelled or stale one is silent.</summary>
    public async Task StartAsync<T>(Func<CancellationToken, Task<T>> fetch, Action<T> apply, Action<Exception>? failed = null)
    {
        Supersede();
        var cts = _cts = new CancellationTokenSource();
        var generation = ++_generation;
        SetLoading(true);
        CrashTrail.Default.Mark("load", $"start gen={generation}");
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            var result = await fetch(cts.Token).ConfigureAwait(true);
            if (generation == _generation && !cts.IsCancellationRequested)
            {
                CrashTrail.Default.Mark("load", $"apply gen={generation}");
                apply(result);
            }
            else
            {
                CrashTrail.Default.Mark("load", $"stale dropped gen={generation}");
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded, cancelled or the owner left: nothing to show.
            CrashTrail.Default.Mark("load", $"cancelled gen={generation}");
        }
        catch (Exception ex) when (generation == _generation && !cts.IsCancellationRequested)
        {
            failed?.Invoke(ex);
        }
        catch (Exception)
        {
            // A stale load that failed: its screen is gone.
        }
        finally
        {
            if (generation == _generation)
            {
                SetLoading(false);
                _cts = null;
                if (!cts.IsCancellationRequested)
                    _completed?.Invoke(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }

            // Each load disposes its own source; a cancelled token stays readable.
            cts.Dispose();
        }
    }

    /// <summary>Drops the load running, if any; its answer will be ignored.</summary>
    public void Cancel()
    {
        Supersede();
        _generation++;
        SetLoading(false);
    }

    public void Dispose() => Cancel();

    private void Supersede()
    {
        var previous = _cts;
        _cts = null;
        if (previous is null)
            return;

        previous.Cancel();
    }

    private void SetLoading(bool value)
    {
        if (IsLoading == value)
            return;

        IsLoading = value;
        _loadingChanged?.Invoke(value);
    }
}
