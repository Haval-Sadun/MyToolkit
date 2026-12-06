using System.Net;
using MyToolkit.Logging;

namespace MyToolkit.Services.Net;

/// <summary>A loopback-only HTTP listener that hands every request to one handler: the way to give a platform player, web view or other component a URL for bytes only the app can produce (a decrypted, cached or proxied stream). Starts on first use and restarts on the next use if the listener dies. Platform-free.</summary>
/// <param name="handle">Called for every request and must catch everything itself, since its task is not observed.</param>
/// <param name="logger">Optional; start-up and failure events are logged as <c>{area}.listening</c>, <c>{area}.bind_failed</c> and <c>{area}.listener_stopped</c>.</param>
/// <param name="firstPort">Ports are tried from here, in turn, in case another app holds one: <see cref="HttpListener"/> prefixes need a concrete port up front.</param>
/// <param name="portCount">How many ports to try.</param>
/// <param name="area">The log event prefix.</param>
public sealed class LoopbackServer(Func<HttpListenerContext, Task> handle, AppLogger? logger = null, int firstPort = 48231, int portCount = 8, string area = "loopback") : IDisposable
{
    private readonly object _startGate = new();
    private HttpListener? _listener;
    private int _port;
    private long _requests;
    private volatile bool _disposed;

    /// <summary>0 until started.</summary>
    public int Port => Volatile.Read(ref _port);

    /// <summary>Starts the listener if needed and returns its port. Throws when no port in the range could be bound.</summary>
    public int EnsureStarted()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Volatile.Read(ref _listener) is not null)
            return Volatile.Read(ref _port);

        lock (_startGate)
        {
            if (_listener is not null)
                return _port;

            ObjectDisposedException.ThrowIf(_disposed, this);
            Exception? lastFailure = null;
            foreach (var candidate in Enumerable.Range(firstPort, portCount))
            {
                var listener = new HttpListener();
                try
                {
                    listener.Prefixes.Add($"http://127.0.0.1:{candidate}/");
                    listener.Start();

                    // Port first, published with release semantics: a thread that sees the listener must see its port (ARM reorders plain writes).
                    Volatile.Write(ref _port, candidate);
                    Volatile.Write(ref _listener, listener);
                    _ = ServeForeverAsync(listener);
                    logger?.LogEvent($"{area}.listening", ("port", candidate));
                    return candidate;
                }
                catch (Exception ex)
                {
                    lastFailure = ex;
                    listener.Close();
                    logger?.LogEvent($"{area}.bind_failed", ("port", candidate), ("error", LogEvents.Describe(ex)));
                }
            }

            throw new InvalidOperationException($"Could not bind the loopback server ({area}) to any port.", lastFailure);
        }
    }

    public void Dispose()
    {
        lock (_startGate)
        {
            _disposed = true;
        }

        try
        {
            _listener?.Stop();
            _listener?.Close();
        }
        catch
        {
            // Best effort: the process is going away either way.
        }
    }

    // A handler that throws, even before its first await, must not end the serve loop.
    private async Task RunHandlerAsync(HttpListenerContext context)
    {
        try
        {
            await handle(context).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger?.LogErrorEvent($"{area}.handler_failed", ex);
            try
            {
                context.Response.Abort();
            }
            catch
            {
                // Already closed.
            }
        }
    }

    private async Task ServeForeverAsync(HttpListener listener)
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Expected after Dispose. Any other time requests now go nowhere: say so, and let the next EnsureStarted bind a fresh listener.
                if (!_disposed)
                {
                    logger?.LogErrorEvent($"{area}.listener_stopped", ex, ("port", Port), ("requests_served", Interlocked.Read(ref _requests)));
                    // Close first, then forget it: another thread binding in between would find the port still taken and move to the next one.
                    try
                    {
                        listener.Close();
                    }
                    catch
                    {
                        // Already dead.
                    }

                    Interlocked.CompareExchange(ref _listener, null, listener);
                }

                return;
            }

            Interlocked.Increment(ref _requests);
            _ = RunHandlerAsync(context);
        }
    }
}
