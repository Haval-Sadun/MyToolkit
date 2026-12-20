using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace MyToolkit.Services.Net;

/// <summary>Connects over TCP the way RFC 8305 (Happy Eyeballs) asks: IPv6 and IPv4 addresses alternate, IPv6 first, because on mobile networks IPv4 often sits behind a slow carrier NAT while IPv6 is direct. A host often has several addresses and one may be dead (a VPN's IPv6 route that drops packets, a CDN node that is down): trying them one after another would wait out the OS connect timeout on each. Instead the next address starts after a short stagger while the earlier ones keep going, each attempt has its own time limit, and the first to connect wins. Plug <see cref="ConnectAsync"/> into <c>SocketsHttpHandler.ConnectCallback</c>.</summary>
public static class HappyEyeballsConnector
{
    /// <summary>How long an address gets before the next one is started alongside it.</summary>
    public static readonly TimeSpan Stagger = TimeSpan.FromMilliseconds(250);

    /// <summary>How long one address may take to connect.</summary>
    public static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(4);

    // A host that did not resolve is not looked up again for a second: offline runs would repeat the failing lookup (a first-chance exception each) for every request. Only HostNotFound is cached: a transient failure (TryAgain, offline) must not make a quick retry fail.
    private static readonly ConcurrentDictionary<string, DateTime> Unresolvable = new();
    private static readonly TimeSpan UnresolvableFor = TimeSpan.FromSeconds(1);

    /// <summary>Forgets failed lookups, e.g. when the network came back.</summary>
    public static void ForgetUnresolvable() => Unresolvable.Clear();

    /// <summary>The families alternate, IPv6 first; each family keeps its own order.</summary>
    public static IEnumerable<IPAddress> Order(IEnumerable<IPAddress> addresses)
    {
        var v6 = addresses.Where(address => address.AddressFamily != AddressFamily.InterNetwork).ToList();
        var v4 = addresses.Where(address => address.AddressFamily == AddressFamily.InterNetwork).ToList();
        for (var i = 0; i < Math.Max(v6.Count, v4.Count); i++)
        {
            if (i < v6.Count)
                yield return v6[i];

            if (i < v4.Count)
                yield return v4[i];
        }
    }

    public static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        if (Unresolvable.TryGetValue(host, out var until) && until > DateTime.UtcNow)
            throw new SocketException((int)SocketError.HostNotFound);

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.HostNotFound)
        {
            Unresolvable[host] = DateTime.UtcNow.Add(UnresolvableFor);
            throw;
        }

        var port = context.DnsEndPoint.Port;
        return await RaceAsync(Order(addresses).Distinct().ToList(), (address, token) => ConnectOneAsync(address, port, token), Stagger, AttemptTimeout, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<Stream> ConnectOneAsync(IPAddress address, int port, CancellationToken cancellationToken)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(address, port, cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Starts <paramref name="connect"/> for the first address, the next one every <paramref name="stagger"/> while none has connected (or at once when one fails), and returns the first success. Losers are cancelled, and one that still connects is disposed. All failing throws the last error; an attempt over <paramref name="attemptTimeout"/> counts as a failed one.</summary>
    public static async Task<T> RaceAsync<T>(IReadOnlyList<IPAddress> addresses, Func<IPAddress, CancellationToken, ValueTask<T>> connect, TimeSpan stagger, TimeSpan attemptTimeout, CancellationToken cancellationToken) where T : IDisposable
    {
        if (addresses.Count == 0)
            throw new SocketException((int)SocketError.HostNotFound);

        using var race = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var running = new List<Task<T>>();
        var next = 0;
        Exception? last = null;
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (next < addresses.Count)
                    running.Add(AttemptAsync(addresses[next++]));
                else if (running.Count == 0)
                    throw last ?? new SocketException((int)SocketError.HostNotFound);

                var anyDone = Task.WhenAny(running);
                if (next < addresses.Count && await Task.WhenAny(anyDone, Task.Delay(stagger, race.Token)).ConfigureAwait(false) != anyDone)
                    continue;

                var finished = await anyDone.ConfigureAwait(false);
                running.Remove(finished);
                try
                {
                    return await finished.ConfigureAwait(false);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    last = ex;
                }
            }
        }
        finally
        {
            race.Cancel();
            foreach (var loser in running)
                _ = loser.ContinueWith(static task => DisposeLateWinner(task), TaskScheduler.Default);
        }

        async Task<T> AttemptAsync(IPAddress address)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(race.Token);
            limit.CancelAfter(attemptTimeout);
            try
            {
                return await connect(address, limit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!race.IsCancellationRequested)
            {
                throw new SocketException((int)SocketError.TimedOut);
            }
        }
    }

    // An attempt that connected after the race was decided: close it, and mark a failure as seen.
    private static void DisposeLateWinner<T>(Task<T> task) where T : IDisposable
    {
        if (task.IsCompletedSuccessfully)
            task.Result.Dispose();
        else
            _ = task.Exception;
    }
}
