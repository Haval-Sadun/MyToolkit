using System.Collections.Concurrent;

namespace MyToolkit.Services.Concurrency;

/// <summary>Coalesces concurrent requests for the same key into one shared in-flight <see cref="Task{T}"/>,
/// preventing duplicate network work when the same resource is requested simultaneously by multiple callers.</summary>
public sealed class SingleFlight<T>
{
    // Lazy<Task<T>>: GetOrAdd's own factory can run more than once under contention; Lazy guarantees the work itself starts exactly once.
    private readonly ConcurrentDictionary<string, Lazy<Task<T>>> _inflight = new();

    /// <summary>Returns the shared in-flight Task for <paramref name="key"/>, starting
    /// <paramref name="work"/> if none is running yet. <paramref name="work"/> receives
    /// <see cref="CancellationToken.None"/> — the shared fetch must not be cancellable by any
    /// individual caller. Callers should apply <c>.WaitAsync(cancellationToken)</c> on the returned
    /// Task to honour their own cancellation independently without affecting other waiters.</summary>
    public Task<T> GetOrRunAsync(string key, Func<CancellationToken, Task<T>> work)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        // Wrap so a sync throw becomes a faulted Task, never a poisoned Lazy.
        var lazy = _inflight.GetOrAdd(key, _ => new Lazy<Task<T>>(() =>
        {
            try { return work(CancellationToken.None); }
            catch (Exception ex) { return Task.FromException<T>(ex); }
        }));
        var task = lazy.Value;

        // Every caller (winner and losers alike) races to clean up once the shared task finishes —
        // harmless: TryRemove's value-match makes only the first one actually succeed.
        _ = RemoveWhenDoneAsync(key, lazy, task);
        return task;
    }

    // Flights of the cancellable overload: separate from _inflight, so do not mix the two overloads on one key.
    private readonly Dictionary<string, Flight> _flights = new();
    private readonly Lock _gate = new();

    private sealed class Flight
    {
        public CancellationTokenSource Cancel { get; } = new();

        public TaskCompletionSource<T> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // Guarded by _gate.
        public int Waiters { get; set; }

        public bool Done { get; set; }
    }

    /// <summary>Like <see cref="GetOrRunAsync(string, Func{CancellationToken, Task{T}})"/>, but <paramref name="work"/>'s token is cancelled once every waiter's <paramref name="cancellationToken"/> has cancelled and <paramref name="linger"/> passed with nobody joining; a caller after that starts a new run, which may overlap the cancelled one still finishing.</summary>
    public async Task<T> GetOrRunAsync(string key, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken, TimeSpan linger = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        cancellationToken.ThrowIfCancellationRequested();

        Flight? flight;
        var start = false;
        lock (_gate)
        {
            if (!_flights.TryGetValue(key, out flight))
            {
                flight = new Flight();
                _flights[key] = flight;
                start = true;
            }

            flight.Waiters++;
        }

        if (start)
            _ = RunAsync(key, flight, work);

        try
        {
            return await flight.Result.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Leave(key, flight, linger);
            throw;
        }
    }

    private async Task RunAsync(string key, Flight flight, Func<CancellationToken, Task<T>> work)
    {
        try
        {
            flight.Result.TrySetResult(await work(flight.Cancel.Token).ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            flight.Result.TrySetException(ex);

            // Waiters still get it; a run every waiter left must not surface as an unobserved task exception.
            _ = flight.Result.Task.Exception;
        }
        finally
        {
            lock (_gate)
            {
                flight.Done = true;
                RemoveIfCurrent(key, flight);
            }

            flight.Cancel.Dispose();
        }
    }

    // Caller holds _gate.
    private void RemoveIfCurrent(string key, Flight flight)
    {
        if (_flights.TryGetValue(key, out var current) && current == flight)
            _flights.Remove(key);
    }

    private void Leave(string key, Flight flight, TimeSpan linger)
    {
        lock (_gate)
        {
            if (--flight.Waiters > 0 || flight.Done)
                return;

            if (linger <= TimeSpan.Zero)
                RemoveIfCurrent(key, flight);
        }

        if (linger > TimeSpan.Zero)
        {
            _ = CancelUnlessRejoinedAsync(key, flight, linger);
            return;
        }

        Cancel(flight);
    }

    // A caller that comes back within the linger (e.g. a play right after its preload was dropped) joins the run instead of restarting it.
    private async Task CancelUnlessRejoinedAsync(string key, Flight flight, TimeSpan linger)
    {
        await Task.Delay(linger).ConfigureAwait(false);
        lock (_gate)
        {
            if (flight.Waiters > 0 || flight.Done)
                return;

            RemoveIfCurrent(key, flight);
        }

        Cancel(flight);
    }

    private static void Cancel(Flight flight)
    {
        try
        {
            flight.Cancel.Cancel();
        }
        catch (Exception ex) when (ex is ObjectDisposedException or AggregateException)
        {
            // The run finished between the check and the cancel, or a cancel callback threw.
        }
    }

    private async Task RemoveWhenDoneAsync(string key, Lazy<Task<T>> lazy, Task<T> task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch
        {
            // The real exception already reaches whoever awaits the Task this method returned to
            // GetOrRunAsync's own caller — this catch exists only so cleanup still runs on failure.
        }

        _inflight.TryRemove(new KeyValuePair<string, Lazy<Task<T>>>(key, lazy));
    }
}
