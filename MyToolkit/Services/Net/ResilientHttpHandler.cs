using MyToolkit.Logging;
using System.Diagnostics;
using System.Net;
using System.Net.Quic;

namespace MyToolkit.Services.Net;

/// <summary>Sends requests over HTTP/3 (QUIC) or TCP, whichever the network lets through (some company VPNs reset TCP but let QUIC through), and retries once on a pooled connection the server had already closed. Wrap the transport with it; see <see cref="ResilientHttp"/>.</summary>
// Expected failures (QUIC probe timeouts, stale connections) are handled here; NonUserCode keeps the debugger from breaking on them and freezing the app.
public sealed class ResilientHttpHandler : DelegatingHandler
{
    private readonly ResilientHttpOptions _options;
    private readonly HttpMessageInvoker? _quicTransport;

    public ResilientHttpHandler(HttpMessageHandler inner, ResilientHttpOptions? options = null) : base(inner)
    {
        _options = options ?? new ResilientHttpOptions();
        _quicTransport = _options.QuicTransport is null ? null : new HttpMessageInvoker(_options.QuicTransport, disposeHandler: false);
    }

    [DebuggerNonUserCode]
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!CanTryQuic(request))
            return await SendRetryingStaleConnectionAsync(request, cancellationToken).ConfigureAwait(false);

        var host = request.RequestUri!.Host;
        var enabled = _options.UseQuic();
        return enabled && !_options.Health.IsBlocked(host)
            ? await QuicThenTcpAsync(request, host, cancellationToken).ConfigureAwait(false)
            : await TcpThenQuicAsync(request, host, enabled, cancellationToken).ConfigureAwait(false);
    }

    // A pooled connection the server closed while idle fails with "response ended prematurely" before any byte came back: sending it once more on a fresh connection is safe for a request that can be replayed.
    [DebuggerNonUserCode]
    private async Task<HttpResponseMessage> SendRetryingStaleConnectionAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex) when (IsStaleConnection(ex) && CanReplay(request) && !cancellationToken.IsCancellationRequested)
        {
            Log("http.stale_connection_retry", ex);
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool IsStaleConnection(HttpRequestException ex) => ex.HttpRequestError == HttpRequestError.ResponseEnded || ex.InnerException is HttpIOException { HttpRequestError: HttpRequestError.ResponseEnded };

    // Bodies that are written again on every send (string, bytes, JSON) can be replayed; a streamed one cannot.
    private static bool CanReplay(HttpRequestMessage request) => request.Content is null or ByteArrayContent or System.Net.Http.Json.JsonContent;

    private bool CanTryQuic(HttpRequestMessage request) =>
        (_quicTransport is not null || QuicConnection.IsSupported)
        && request.Method == HttpMethod.Get
        && request.Content is null
        && request.RequestUri is { IsAbsoluteUri: true, Scheme: "https" }
        && (_options.ShouldTryQuic?.Invoke(request) ?? true);

    [DebuggerNonUserCode]
    private async Task<HttpResponseMessage> QuicThenTcpAsync(HttpRequestMessage request, string host, CancellationToken cancellationToken)
    {
        var tcpRequest = Clone(request);
        try
        {
            return await SendQuicAsync(request, host, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsNetworkFailure(ex, cancellationToken))
        {
            _options.Health.Block(host, _options.BlockFor);
            Log("quic.failed_fallback_tcp", ex);
            try
            {
                return await base.SendAsync(tcpRequest, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException)
            {
                // TCP is blocked too: QUIC may be the only way through, so keep trying it.
                _options.Health.Unblock(host);
                throw;
            }
        }
    }

    // Switch off (or QUIC paused for this site): TCP first; if it fails QUIC gets a try, and when that works the app is told.
    [DebuggerNonUserCode]
    private async Task<HttpResponseMessage> TcpThenQuicAsync(HttpRequestMessage request, string host, bool enabled, CancellationToken cancellationToken)
    {
        var quicRequest = Clone(request);
        try
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException tcpError) when (!cancellationToken.IsCancellationRequested)
        {
            Log("quic.tcp_blocked_trying_quic", tcpError);
            HttpResponseMessage response;
            try
            {
                response = await SendQuicAsync(quicRequest, host, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (IsNetworkFailure(ex, cancellationToken))
            {
                throw tcpError;
            }

            if (!enabled)
                _options.OnQuicRescue?.Invoke();

            return response;
        }
    }

    [DebuggerNonUserCode]
    private async Task<HttpResponseMessage> SendQuicAsync(HttpRequestMessage request, string host, CancellationToken cancellationToken)
    {
        request.Version = HttpVersion.Version30;
        request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.Health.HasWorked(host) ? _options.QuicTimeout : _options.ProbeTimeout);
        var response = _quicTransport is null
            ? await base.SendAsync(request, timeout.Token).ConfigureAwait(false)
            : await _quicTransport.SendAsync(request, timeout.Token).ConfigureAwait(false);

        _options.Health.MarkWorked(host);
        return response;
    }

    private static bool IsNetworkFailure(Exception ex, CancellationToken cancellationToken) => !cancellationToken.IsCancellationRequested && ex is HttpRequestException or QuicException or OperationCanceledException;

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

    private static HttpRequestMessage Clone(HttpRequestMessage request)
    {
        var copy = new HttpRequestMessage(request.Method, request.RequestUri);
        foreach (var header in request.Headers)
            copy.Headers.TryAddWithoutValidation(header.Key, header.Value);

        return copy;
    }
}
