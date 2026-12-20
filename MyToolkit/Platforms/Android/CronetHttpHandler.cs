using System.Net;
using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Services.Net;
using Java.Nio;
using Java.Util.Concurrent;
using Xamarin.Chromium.CroNet;

namespace MyToolkit.Platforms.Android;

/// <summary>HTTP/3 for Android, where .NET has no QUIC: GETs go through Chrome's network stack (Cronet), with a QUIC hint so the first request already uses it.</summary>
public sealed class CronetHttpHandler : HttpMessageHandler, IQuicSessionReset
{
    private const int MaxEngines = 6;
    private const long ResetThrottleMs = 5000;
    private const long MinEngineAgeForTimeoutMs = 10_000;
    private const int ReadBufferBytes = 64 * 1024;

    // Shared by every client: engines are heavy. One per media host, because a QUIC hint is fixed when the engine is built and the rrN---sn-xxx hosts differ per video.
    private static readonly Dictionary<string, EngineSlot> Engines = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Lock EngineLock = new();
    private static readonly IExecutor Executor = Executors.NewCachedThreadPool()!;
    private static readonly Dictionary<string, long> LastResetTicks = new(StringComparer.OrdinalIgnoreCase);

    public void ResetSession(string host, string reason) => Reset(host, reason, afterTimeout: true);

    /// <summary>Drops every engine, e.g. after the device switched networks: sessions on the old one are dead.</summary>
    public static void ResetAll(string reason)
    {
        string[] hosts;
        lock (EngineLock)
            hosts = [.. Engines.Keys];

        foreach (var host in hosts)
            Reset(host, reason, force: true);
    }

    // Fresh engine = fresh QUIC session, old requests finish first; throttled per host unless forced (network change).
    private static void Reset(string host, string reason, EngineSlot? failedOn = null, bool afterTimeout = false, bool force = false)
    {
        EngineSlot? idle = null;
        lock (EngineLock)
        {
            // A failure on an engine that was already replaced says nothing about the new one.
            if (!Engines.TryGetValue(host, out var slot) || (failedOn is not null && failedOn != slot))
                return;

            // A header timeout takes 8 s: one on an engine younger than that started on its predecessor.
            var now = Environment.TickCount64;
            if (!force && afterTimeout && now - slot.CreatedTicks < MinEngineAgeForTimeoutMs)
                return;

            if (!force && LastResetTicks.TryGetValue(host, out var last) && now - last < ResetThrottleMs)
                return;

            if (LastResetTicks.Count >= 64)
                LastResetTicks.Clear();

            LastResetTicks[host] = now;
            Engines.Remove(host);
            slot.Retired = true;
            if (slot.InFlight == 0)
                idle = slot;
        }

        idle?.ShutdownLater();
        ServiceHelper.GetSafe<AppLogger>()?.LogEvent("cronet.engine_reset", ("host", host), ("reason", reason));
    }

    // Errors that mean the session or path is dead, so a new engine can help; offline, DNS and refused connections would fail on a new one too.
    private static string? ResetReason(CronetException? error) => (error as NetworkException)?.ErrorCode switch
    {
        NetworkException.ErrorQuicProtocolFailed => "quic_protocol",
        NetworkException.ErrorTimedOut => "timed_out",
        NetworkException.ErrorConnectionTimedOut => "connection_timed_out",
        NetworkException.ErrorNetworkChanged => "network_changed",
        _ => null,
    };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri ?? throw new InvalidOperationException("No request URI.");
        cancellationToken.ThrowIfCancellationRequested();
        var slot = Acquire(uri.Host);
        var started = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var callback = new Callback(request, started, slot);
        try
        {
            var builder = slot.Engine.NewUrlRequestBuilder(uri.AbsoluteUri, callback, Executor)!;
            builder.SetHttpMethod(request.Method.Method);
            foreach (var header in request.Headers)
                builder.AddHeader(header.Key, string.Join(", ", header.Value));

            var urlRequest = builder.Build()!;
            callback.Attach(urlRequest);
            urlRequest.Start();
            callback.CancelOn(cancellationToken);
        }
        catch
        {
            // Never started: no terminal callback will release the slot.
            callback.Release();
            throw;
        }

        return started.Task;
    }

    // Counts the request in under the lock, so an engine can never be shut down between being picked and being used.
    private static EngineSlot Acquire(string host)
    {
        EngineSlot? evicted = null;
        EngineSlot slot;
        lock (EngineLock)
        {
            if (!Engines.TryGetValue(host, out slot!))
            {
                if (Engines.Count >= MaxEngines)
                    evicted = EvictIdleOldest();

                var builder = new CronetEngine.Builder(Microsoft.Maui.ApplicationModel.Platform.AppContext)
                    .EnableQuic(true)!
                    .EnableHttp2(true)!
                    .AddQuicHint(host, 443, 443)!;
                slot = new EngineSlot(builder.Build()!, host);
                Engines[host] = slot;
            }

            slot.InFlight++;
            slot.LastUsedTicks = Environment.TickCount64;
        }

        evicted?.ShutdownLater();
        return slot;
    }

    // Only an engine with no running request goes; if all are busy the pool grows past the cap until one is idle.
    private static EngineSlot? EvictIdleOldest()
    {
        string? oldestHost = null;
        var oldestTicks = long.MaxValue;
        foreach (var (host, candidate) in Engines)
        {
            if (candidate.InFlight > 0 || candidate.LastUsedTicks >= oldestTicks)
                continue;

            oldestHost = host;
            oldestTicks = candidate.LastUsedTicks;
        }

        if (oldestHost is null)
            return null;

        var evicted = Engines[oldestHost];
        Engines.Remove(oldestHost);
        return evicted;
    }

    private sealed class EngineSlot(CronetEngine engine, string host)
    {
        public CronetEngine Engine { get; } = engine;

        public int InFlight;

        public long CreatedTicks { get; } = Environment.TickCount64;

        public long LastUsedTicks;

        // Reset and out of the cache: shut down once its last request ends.
        public bool Retired;

        public void Release()
        {
            bool shutdown;
            lock (EngineLock)
            {
                InFlight--;
                LastUsedTicks = Environment.TickCount64;
                shutdown = Retired && InFlight == 0;
            }

            if (shutdown)
                ShutdownLater();
        }

        // Off the callback thread and a moment later, so Cronet has finished with the request that just ended.
        public void ShutdownLater() => _ = Task.Delay(1000).ContinueWith(_ => Shutdown(), TaskScheduler.Default);

        // Best effort: a failed shutdown must never fail a request.
        public void Shutdown()
        {
            try
            {
                Engine.Shutdown();
            }
            catch (Exception ex)
            {
                ServiceHelper.GetSafe<AppLogger>()?.LogEvent("cronet.shutdown_failed", ("host", host), ("error", ex.Message));
            }
        }
    }

    // One request: hands the response headers over, then streams the body one Cronet read per consumer read (so it never buffers ahead).
    private sealed class Callback(HttpRequestMessage request, TaskCompletionSource<HttpResponseMessage> started, EngineSlot slot) : UrlRequest.Callback
    {
        private CancellationTokenRegistration _cancelRegistration;
        private int _released;
        private UrlRequest? _urlRequest;
        private ByteBuffer? _buffer;
        private TaskCompletionSource<int>? _pendingRead;
        private ArraySegment<byte> _carry;
        private volatile bool _finished;
        private volatile Exception? _failure;

        public void Attach(UrlRequest urlRequest) => _urlRequest = urlRequest;

        public void Cancel() => _urlRequest?.Cancel();

        // Registered after Start; released with the request so the token never keeps this callback alive.
        public void CancelOn(CancellationToken cancellationToken) => _cancelRegistration = cancellationToken.Register(static state => ((Callback)state!).Cancel(), this);

        // Once per request, whichever way it ends.
        public void Release()
        {
            if (Interlocked.Exchange(ref _released, 1) == 1)
                return;

            _cancelRegistration.Dispose();
            slot.Release();
        }

        public override void OnRedirectReceived(UrlRequest? urlRequest, UrlResponseInfo? info, string? newLocationUrl) => urlRequest?.FollowRedirect();

        public override void OnResponseStarted(UrlRequest? urlRequest, UrlResponseInfo? info)
        {
            var response = new HttpResponseMessage((HttpStatusCode)(info?.HttpStatusCode ?? 0)) { RequestMessage = request, Version = ToVersion(info?.NegotiatedProtocol) };
            var content = new StreamContent(new BodyStream(this));
            response.Content = content;
            var entries = info?.AllHeadersAsList ?? [];
            // Cronet already decoded the body: the encoded length and name no longer describe it.
            var decoded = entries.Any(e => string.Equals(e.Key?.ToString(), "Content-Encoding", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(e.Value?.ToString()) && !string.Equals(e.Value!.ToString()!.Trim(), "identity", StringComparison.OrdinalIgnoreCase));
            foreach (var entry in entries)
            {
                var key = entry.Key?.ToString();
                var value = entry.Value?.ToString();
                if (key is null || value is null)
                    continue;

                if (decoded && (string.Equals(key, "Content-Encoding", StringComparison.OrdinalIgnoreCase) || string.Equals(key, "Content-Length", StringComparison.OrdinalIgnoreCase)))
                    continue;

                if (!response.Headers.TryAddWithoutValidation(key, value))
                    content.Headers.TryAddWithoutValidation(key, value);
            }

            started.TrySetResult(response);
        }

        public override void OnReadCompleted(UrlRequest? urlRequest, UrlResponseInfo? info, ByteBuffer? byteBuffer) => _pendingRead?.TrySetResult(byteBuffer is null ? 0 : byteBuffer.Position());

        public override void OnSucceeded(UrlRequest? urlRequest, UrlResponseInfo? info)
        {
            _finished = true;
            _pendingRead?.TrySetResult(0);
            Release();
        }

        public override void OnFailed(UrlRequest? urlRequest, UrlResponseInfo? info, CronetException? error)
        {
            if (ResetReason(error) is { } reason && request.RequestUri is { } uri)
                Reset(uri.Host, reason, slot);

            _failure = new HttpRequestException(error?.Message ?? "Cronet request failed.", error);
            _finished = true;
            // Before the headers arrived this is the request's failure; after, the body read's.
            if (!started.TrySetException(_failure))
                _pendingRead?.TrySetException(_failure);

            Release();
        }

        public override void OnCanceled(UrlRequest? urlRequest, UrlResponseInfo? info)
        {
            // Kept so a read after the cancel throws instead of looking like a clean end of the body.
            var cancelled = _failure ??= new OperationCanceledException();
            _finished = true;
            if (!started.TrySetCanceled())
                _pendingRead?.TrySetException(cancelled);

            Release();
        }

        // What Cronet negotiated, not what was asked for: it falls back to h2/http1.1 when QUIC is blocked.
        private static Version ToVersion(string? protocol) => protocol switch
        {
            not null when protocol.StartsWith("h3", StringComparison.OrdinalIgnoreCase) || protocol.StartsWith("quic", StringComparison.OrdinalIgnoreCase) => HttpVersion.Version30,
            "h2" => HttpVersion.Version20,
            _ => HttpVersion.Version11,
        };

        private async ValueTask<int> ReadAsync(Memory<byte> destination, CancellationToken cancellationToken)
        {
            if (_carry.Count > 0)
                return TakeCarry(destination);

            if (_failure is not null)
                throw _failure;

            if (_finished || destination.Length == 0)
                return 0;

            _buffer ??= ByteBuffer.AllocateDirect(ReadBufferBytes)!;
            _buffer.Clear();
            var pending = _pendingRead = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var registration = cancellationToken.Register(Cancel);
            try
            {
                _urlRequest!.Read(_buffer);
            }
            catch (Java.Lang.IllegalStateException ex)
            {
                // The request ended between the checks above and this read.
                throw _failure ?? new HttpRequestException("Cronet request ended.", ex);
            }

            var read = await pending.Task.ConfigureAwait(false);
            if (read == 0)
                return 0;

            var bytes = new byte[read];
            _buffer.Flip();
            _buffer.Get(bytes);
            _carry = new ArraySegment<byte>(bytes);
            return TakeCarry(destination);
        }

        private int TakeCarry(Memory<byte> destination)
        {
            var take = Math.Min(_carry.Count, destination.Length);
            _carry.AsMemory(0, take).CopyTo(destination);
            _carry = take == _carry.Count ? default : new ArraySegment<byte>(_carry.Array!, _carry.Offset + take, _carry.Count - take);
            return take;
        }

        private sealed class BodyStream(Callback owner) : Stream
        {
            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => owner.ReadAsync(buffer, cancellationToken);

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => owner.ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

            public override int Read(byte[] buffer, int offset, int count) => owner.ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();

            protected override void Dispose(bool disposing)
            {
                if (disposing && !owner._finished)
                    owner.Cancel();

                base.Dispose(disposing);
            }

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
