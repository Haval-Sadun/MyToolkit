using System.Net;

namespace MyToolkit.Services.Net;

/// <summary>Builds the app's <see cref="HttpClient"/>s: gzip, IPv4-first connect, QUIC with a TCP fallback, and pooled connections that retire before a server's idle close. One client per concern (metadata, streaming, downloads) is the house rule, so this is a factory, not a singleton.</summary>
public static class ResilientHttp
{
    /// <summary>The transport every client sits on.</summary>
    public static SocketsHttpHandler CreateTransport() => new()
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        ConnectCallback = Ipv4FirstConnector.ConnectAsync,
        // Dropped before the server's own idle close, so a stale pooled connection is rarely reused; the lifetime re-resolves DNS now and then.
        PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30),
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
    };

    /// <param name="timeout">Null keeps HttpClient's default (100 s).</param>
    /// <param name="options">Null uses the defaults: QUIC first with a TCP fallback, and one retry on a stale pooled connection.</param>
    public static HttpClient Create(TimeSpan? timeout = null, ResilientHttpOptions? options = null)
    {
        var client = new HttpClient(new ResilientHttpHandler(CreateTransport(), options));
        if (timeout is { } value)
            client.Timeout = value;

        return client;
    }
}
