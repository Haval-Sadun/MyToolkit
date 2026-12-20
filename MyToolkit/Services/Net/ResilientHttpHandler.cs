using MyToolkit.Logging;
using System.Diagnostics;
using System.Net;
using System.Net.Quic;

namespace MyToolkit.Services.Net;

/// <summary>Sends each request over exactly one transport, picked by <see cref="ResilientHttpOptions.UseQuic"/>: HTTP/3 (QUIC) or TCP. There is no fallback between them. TCP requests retry once on a pooled connection the server had already closed. Wrap the transport with it; see <see cref="ResilientHttp"/>.</summary>
// Expected failures (timeouts, stale connections) are handled here; NonUserCode keeps the debugger from breaking on them and freezing the app.
public sealed class ResilientHttpHandler : DelegatingHandler
{
    private readonly ResilientHttpOptions _options;
    private readonly HttpMessageInvoker? _quicTransport;

    public ResilientHttpHandler(HttpMessageHandler inner, ResilientHttpOptions? options = null) : base(inner)
    {
        _options = options ?? new ResilientHttpOptions();
        _quicTransport = _options.QuicTransport is null ? null : new HttpMessageInvoker(_options.QuicTransport, disposeHandler: false);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var quic = UsesHttp3(request);
        request.Options.Set(ResilientHttp.Transport, quic ? "quic" : "tcp");
        return quic ? SendHttp3Async(request, cancellationToken) : SendRetryingStaleConnectionAsync(request, cancellationToken);
    }

    // The switch is read per request so a settings change applies at once; a platform without any HTTP/3 stack has nothing to switch, so it stays on TCP.
    private bool UsesHttp3(HttpRequestMessage request) =>
        _options.UseQuic()
        && (_quicTransport is not null || QuicConnection.IsSupported)
        && request.Method == HttpMethod.Get
        && request.Content is null
        && request.RequestUri is { IsAbsoluteUri: true, Scheme: "https" }
        && (_options.ShouldTryQuic?.Invoke(request) ?? true);

    // Only the wait for the response headers is limited, so a long body is never cut off.
    [DebuggerNonUserCode]
    private async Task<HttpResponseMessage> SendHttp3Async(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Version = HttpVersion.Version30;
        request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_options.QuicTimeout);
        var started = Stopwatch.GetTimestamp();
        try
        {
            return _quicTransport is null
                ? await base.SendAsync(request, limit.Token).ConfigureAwait(false)
                : await _quicTransport.SendAsync(request, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            var timeout = new HttpRequestException(HttpRequestError.ConnectionError, $"HTTP/3 request to {request.RequestUri!.Host} timed out after {(int)_options.QuicTimeout.TotalSeconds} s.", new TimeoutException());
            Log("http.quic_timeout", timeout);
            (_options.QuicTransport as IQuicSessionReset)?.ResetSession(request.RequestUri!.Host, "quic_timeout");
            throw timeout;
        }
        catch (OperationCanceledException) when (_options.ResetAbandonedQuicAfter is { } after && after > TimeSpan.Zero && Stopwatch.GetElapsedTime(started) >= after)
        {
            // The caller's own limit gave up on a silent session: the next try must not land on it again.
            (_options.QuicTransport as IQuicSessionReset)?.ResetSession(request.RequestUri!.Host, "abandoned");
            throw;
        }
    }

    // A pooled connection the server closed while idle fails with "response ended prematurely" before any byte came back: sending it once more on a fresh connection is safe for a request that can be replayed.
    [DebuggerNonUserCode]
    private async Task<HttpResponseMessage> SendRetryingStaleConnectionAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // Disposed once the headers are in, so the limit never reaches the body read.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (_options.HeaderTimeout is { } headerTimeout && headerTimeout > TimeSpan.Zero && IsSmallRequest(request))
            limit.CancelAfter(headerTimeout);

        try
        {
            try
            {
                return await base.SendAsync(request, limit.Token).ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (IsStaleConnection(ex) && CanReplay(request) && !limit.IsCancellationRequested)
            {
                Log("http.stale_connection_retry", ex);
                return await base.SendAsync(request, limit.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            var timeout = new HttpRequestException(HttpRequestError.ConnectionError, $"Request to {request.RequestUri?.Host} got no response headers within {_options.HeaderTimeout!.Value.TotalSeconds:0.#} s.", new TimeoutException());
            Log("http.header_timeout", timeout);
            throw timeout;
        }
    }

    // A large or unsized upload takes as long as it takes; only bodiless and small requests are timed.
    private static bool IsSmallRequest(HttpRequestMessage request) => request.Content is null || request.Content.Headers.ContentLength is <= 64 * 1024;

    private static bool IsStaleConnection(HttpRequestException ex) => ex.HttpRequestError == HttpRequestError.ResponseEnded || ex.InnerException is HttpIOException { HttpRequestError: HttpRequestError.ResponseEnded };

    // Bodies that are written again on every send (string, bytes, JSON) can be replayed; a streamed one cannot, nor can one marked <see cref="ResilientHttp.NoReplay"/>.
    private static bool CanReplay(HttpRequestMessage request) => !(request.Options.TryGetValue(ResilientHttp.NoReplay, out var noReplay) && noReplay) && request.Content is null or ByteArrayContent or System.Net.Http.Json.JsonContent;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _quicTransport?.Dispose();

        base.Dispose(disposing);
    }

    private void Log(string name, Exception ex)
    {
        if (_options.Log is { } log)
            log(name, ex);
        else
            ServiceHelper.GetSafe<AppLogger>()?.LogEvent(name, ("error", $"{ex.GetType().Name}: {ex.InnerException?.Message ?? ex.Message}"));
    }
}
