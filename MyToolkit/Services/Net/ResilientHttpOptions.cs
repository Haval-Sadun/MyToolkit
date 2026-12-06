namespace MyToolkit.Services.Net;

/// <summary>How <see cref="ResilientHttpHandler"/> behaves; every member has a working default.</summary>
public sealed class ResilientHttpOptions
{
    /// <summary>Read on every request, so a settings switch applies at once. Off sends over TCP first and still tries QUIC when TCP fails.</summary>
    public Func<bool> UseQuic { get; init; } = () => true;

    /// <summary>Carries the HTTP/3 requests where .NET has no QUIC of its own (Android: a Cronet handler). Owned by the caller and shared by every client built with these options. Null uses the inner handler's QUIC where the OS has it.</summary>
    public HttpMessageHandler? QuicTransport { get; init; }

    /// <summary>Narrows which requests may try QUIC; every https GET without a body may by default.</summary>
    public Func<HttpRequestMessage, bool>? ShouldTryQuic { get; init; }

    /// <summary>Called when QUIC got through after TCP failed while <see cref="UseQuic"/> was off: the place to tell the user their network blocks TCP.</summary>
    public Action? OnQuicRescue { get; init; }

    /// <summary>Called with an event name and the error when a request had to fall back or retry; the default logs to <see cref="AppLogger"/> if the app has one.</summary>
    public Action<string, Exception>? Log { get; init; }

    public QuicHealth Health { get; init; } = QuicHealth.Shared;

    /// <summary>How long QUIC may take for a site it has answered before.</summary>
    public TimeSpan QuicTimeout { get; init; } = TimeSpan.FromSeconds(8);

    /// <summary>How long it may take for a site not known to speak it: most do not, and the first request pays this wait once.</summary>
    public TimeSpan ProbeTimeout { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>How long a site that refused QUIC goes straight to TCP.</summary>
    public TimeSpan BlockFor { get; init; } = TimeSpan.FromMinutes(10);
}
