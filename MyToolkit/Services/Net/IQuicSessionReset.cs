namespace MyToolkit.Services.Net;

/// <summary>A <see cref="ResilientHttpOptions.QuicTransport"/> that can drop its QUIC session to a host, so the next request opens a fresh one.</summary>
public interface IQuicSessionReset
{
    /// <summary>Called when an HTTP/3 request to <paramref name="host"/> got no response headers in time: the session is likely dead (a dropped UDP mapping).</summary>
    void ResetSession(string host, string reason);
}
