using System.Collections.Concurrent;

namespace MyToolkit.Services.Net;

/// <summary>What is known about HTTP/3 (QUIC) per site: which ones refused it lately and which ones have been seen to work. One instance is shared by every client, so a refusal found by one is known to the rest. Platform-free; the clock is passed in so tests control it.</summary>
public sealed class QuicHealth(Func<DateTime>? now = null)
{
    private readonly Func<DateTime> _now = now ?? (() => DateTime.UtcNow);
    private readonly ConcurrentDictionary<string, DateTime> _blockedUntil = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _worked = new(StringComparer.OrdinalIgnoreCase);

    public static QuicHealth Shared { get; } = new();

    /// <summary>The site a host belongs to: its last two labels, so the many numbered media hosts of one CDN (rr1---sn-x.googlevideo.com) share one verdict.</summary>
    public static string KeyOf(string host)
    {
        var labels = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        return labels.Length <= 2 ? host : string.Join('.', labels[^2..]);
    }

    public bool IsBlocked(string host) => _blockedUntil.TryGetValue(KeyOf(host), out var until) && until > _now();

    /// <summary>True once QUIC has answered for this site, which earns it a longer wait before it is given up on.</summary>
    public bool HasWorked(string host) => _worked.ContainsKey(KeyOf(host));

    public void Block(string host, TimeSpan duration)
    {
        var key = KeyOf(host);
        _worked.TryRemove(key, out _);
        _blockedUntil[key] = _now().Add(duration);
    }

    public void Unblock(string host) => _blockedUntil.TryRemove(KeyOf(host), out _);

    public void MarkWorked(string host)
    {
        var key = KeyOf(host);
        _blockedUntil.TryRemove(key, out _);
        _worked[key] = true;
    }
}
