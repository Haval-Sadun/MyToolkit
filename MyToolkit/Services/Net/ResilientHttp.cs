using System.Net;

namespace MyToolkit.Services.Net;

/// <summary>Builds the app's <see cref="HttpClient"/>s: gzip, a Happy Eyeballs connect with a time limit, HTTP/3 or TCP (no fallback), and pooled connections that retire before a server's idle close. One client per concern (metadata, streaming, downloads) is the house rule, so this is a factory, not a singleton.</summary>
public static class ResilientHttp
{
    /// <summary>Set on a request that must never be sent twice (a publish): the stale-connection retry skips it.</summary>
    public static readonly HttpRequestOptionsKey<bool> NoReplay = new("MyToolkit.NoReplay");

    /// <summary>Set by the handler on every request it sends: "quic" or "tcp", the transport actually used.</summary>
    public static readonly HttpRequestOptionsKey<string> Transport = new("MyToolkit.Transport");

    /// <summary>The transport every client sits on.</summary>
    public static SocketsHttpHandler CreateTransport() => new()
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        ConnectCallback = HappyEyeballsConnector.ConnectAsync,
        // Dropped before the server's own idle close, so a stale pooled connection is rarely reused; the lifetime re-resolves DNS now and then.
        PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30),
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        // Whole connect (lookup plus every raced address); the connector limits each address itself.
        ConnectTimeout = TimeSpan.FromSeconds(10),
    };

    /// <param name="timeout">Null keeps HttpClient's default (100 s).</param>
    /// <param name="options">Null uses the defaults: HTTP/3 or TCP by <c>UseQuic</c> with no fallback, and one retry on a stale pooled connection.</param>
    public static HttpClient Create(TimeSpan? timeout = null, ResilientHttpOptions? options = null)
    {
        var client = new HttpClient(new ResilientHttpHandler(CreateTransport(), options));
        if (timeout is { } value)
            client.Timeout = value;

        return client;
    }
}
