using System.Collections.Concurrent;
using System.Globalization;
using MyToolkit.Services;
using MyToolkit.Storage;

namespace MyToolkit.Converters;

/// <summary>An image URL from the <see cref="ImageDiskCache"/>. One not cached yet is fetched into it first and shown from there (shrunk when the cache has a shrink step, as the original would decode at full size); a failed download leaves the placeholder.</summary>
/// <remarks>An image that could not be fetched (a dead host, not an image) is not asked for again for a few minutes, so a tile rebuilt by a list switch does not repeat the failed request; on Windows a cached file the platform cannot decode (a format without a codec) is skipped the same way.</remarks>
public sealed class CachedImageConverter : IValueConverter
{
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);

    // URL (or file) -> when it may be tried again.
    private static readonly ConcurrentDictionary<string, DateTime> Failed = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string url || string.IsNullOrWhiteSpace(url) || IsRecentlyFailed(url))
            return null;

        var cache = ServiceHelper.GetSafe<ImageDiskCache>();
        if (cache?.TryGetPath(url) is { } path)
            return Decodable(path) ? ImageSource.FromFile(path) : Fail(url);

        // Fetched into the cache first and shown from there: the cache may shrink the file, and an image the platform cannot decode never reaches the image loader (its failed decode is a slow first-chance exception).
        if (cache is not null)
        {
            return ImageSource.FromStream(async token =>
            {
                // A tile that left the screen stops waiting (without throwing: the debugger breaks on each); the download still lands in the cache for the next one.
                var left = new TaskCompletionSource();
                await using var registration = token.Register(() => left.TrySetResult());
                await Task.WhenAny(cache.PrefetchAsync(url), left.Task).ConfigureAwait(false);
                if (token.IsCancellationRequested)
                    return new MemoryStream();

                if (cache.TryGetPath(url) is { } fetched && Decodable(fetched))
                    return File.OpenRead(fetched);

                Fail(url);
                return new MemoryStream();
            });
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var uri) ? ImageSource.FromUri(uri) : null;
    }

    private static object? Fail(string key)
    {
        Failed[key] = DateTime.UtcNow + RetryAfter;
        return null;
    }

    private static bool IsRecentlyFailed(string key) => Failed.TryGetValue(key, out var until) && until > DateTime.UtcNow;

    // Windows decodes PNG, JPEG, GIF, BMP and ICO everywhere; WebP or SVG need a codec that may be missing, and a failed decode is a slow first-chance exception per tile.
    private static bool Decodable(string path)
    {
#if WINDOWS
        if (Failed.TryGetValue(path, out _))
            return false;

        try
        {
            Span<byte> head = stackalloc byte[4];
            using var file = File.OpenRead(path);
            if (file.Read(head) < 4)
                return Fail(path) is not null;

            var known = head is [0x89, 0x50, 0x4E, 0x47] or [0xFF, 0xD8, 0xFF, _] or [0x47, 0x49, 0x46, _] or [0x42, 0x4D, _, _] or [0x00, 0x00, 0x01, 0x00];
            if (!known)
                Fail(path);

            return known;
        }
        catch (IOException)
        {
            return false;
        }
#else
        return true;
#endif
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
