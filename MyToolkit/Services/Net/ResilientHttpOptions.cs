namespace MyToolkit.Services.Net;

/// <summary>How <see cref="ResilientHttpHandler"/> behaves; every member has a working default.</summary>
public sealed class ResilientHttpOptions
{
    /// <summary>Read on every request, so a settings switch applies at once. On sends eligible requests over HTTP/3, off over TCP. Never both: a failure is reported, not retried on the other transport.</summary>
    public Func<bool> UseQuic { get; init; } = () => true;

    /// <summary>Carries the HTTP/3 requests where .NET has no QUIC of its own (Android: a Cronet handler). Owned by the caller and shared by every client built with these options. Null uses the inner handler's QUIC where the OS has it.</summary>
    public HttpMessageHandler? QuicTransport { get; init; }

    /// <summary>Narrows which requests may use HTTP/3 when it is on; every https GET without a body may by default. Everything else goes over TCP.</summary>
    public Func<HttpRequestMessage, bool>? ShouldTryQuic { get; init; }

    /// <summary>Called with an event name and the error when a request timed out or had to be retried; the default logs to <see cref="AppLogger"/> if the app has one.</summary>
    public Action<string, Exception>? Log { get; init; }

    /// <summary>How long an HTTP/3 request may wait for its response headers before it fails.</summary>
    public TimeSpan QuicTimeout { get; init; } = TimeSpan.FromSeconds(8);
}
