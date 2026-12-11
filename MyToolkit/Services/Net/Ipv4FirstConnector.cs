using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace MyToolkit.Services.Net;

/// <summary>Connects over IPv4 first and falls back to IPv6. Many VPNs advertise an IPv6 route that silently drops packets, and Happy Eyeballs can let that route win the race and hang the request. Plug <see cref="ConnectAsync"/> into <c>SocketsHttpHandler.ConnectCallback</c>.</summary>
public static class Ipv4FirstConnector
{
    // A host that did not resolve is not looked up again for a few seconds: offline runs would repeat the failing lookup (a first-chance exception each) for every request. Short, because a retry right after the network returns must not be refused.
    private static readonly ConcurrentDictionary<string, DateTime> Unresolvable = new();
    private static readonly TimeSpan UnresolvableFor = TimeSpan.FromSeconds(4);

    /// <summary>Forgets failed lookups, e.g. when the network came back.</summary>
    public static void ForgetUnresolvable() => Unresolvable.Clear();

    /// <summary>IPv4 addresses first, the rest after, each group in its original order.</summary>
    public static IEnumerable<IPAddress> Order(IEnumerable<IPAddress> addresses) => addresses.OrderBy(address => address.AddressFamily == AddressFamily.InterNetwork ? 0 : 1);

    public static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        if (Unresolvable.TryGetValue(host, out var until) && until > DateTime.UtcNow)
            throw new SocketException((int)SocketError.HostNotFound);

        IPHostEntry entry;
        try
        {
            entry = await Dns.GetHostEntryAsync(host, cancellationToken).ConfigureAwait(false);
        }
        catch (SocketException)
        {
            Unresolvable[host] = DateTime.UtcNow.Add(UnresolvableFor);
            throw;
        }

        Exception? lastError = null;
        foreach (var address in Order(entry.AddressList))
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(address, context.DnsEndPoint.Port, cancellationToken).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception ex)
            {
                lastError = ex;
                socket.Dispose();
            }
        }

        throw lastError ?? new SocketException((int)SocketError.HostNotFound);
    }
}
