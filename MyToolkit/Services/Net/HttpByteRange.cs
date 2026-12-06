using System.Net;

namespace MyToolkit.Services.Net;

/// <summary>The HTTP details of serving bytes to a player or downloader over a <see cref="LoopbackServer"/>: the client's Range header, the response headers for a range, a token in the path, and copying a range. Platform-free.</summary>
public static class HttpByteRange
{
    /// <summary>The path a token is served at: <c>/{prefix}/{token}</c>.</summary>
    public static string TokenPath(string prefix, string token) => $"/{prefix.Trim('/')}/{token}";

    /// <summary>The token of a request URL made with <see cref="TokenPath"/>; null for any other path.</summary>
    public static string? ExtractToken(Uri? requestUrl, string prefix)
    {
        var start = $"/{prefix.Trim('/')}/";
        var path = requestUrl?.AbsolutePath;
        return path is not null && path.StartsWith(start, StringComparison.Ordinal) ? path[start.Length..] : null;
    }

    /// <summary>The client's own Range header. Absent or unparseable means "the whole thing", answered 200 rather than 206.</summary>
    public static (long Start, long? End, bool WasRanged) ParseRange(string? rangeHeader)
    {
        if (string.IsNullOrEmpty(rangeHeader) || !rangeHeader.StartsWith("bytes=", StringComparison.Ordinal))
            return (0, null, false);

        var spec = rangeHeader["bytes=".Length..];
        var dash = spec.IndexOf('-');
        if (dash < 0)
            return (0, null, false);

        var start = long.TryParse(spec[..dash], out var s) ? s : 0;
        long? end = long.TryParse(spec[(dash + 1)..], out var e) ? e : null;
        return (start, end, true);
    }

    /// <summary>Sets status and headers for <c>[start, end]</c> of a <paramref name="total"/>-byte body and returns the clamped end byte.</summary>
    /// <param name="contentType">What the body is; some players refuse <c>application/octet-stream</c> and others sniff the bytes.</param>
    public static long WriteHeaders(HttpListenerResponse response, string contentType, long start, long? requestedEnd, bool wasRanged, long total)
    {
        var end = Math.Min(requestedEnd ?? total - 1, total - 1);

        response.StatusCode = wasRanged ? 206 : 200;
        response.ContentType = contentType;
        response.ContentLength64 = end - start + 1;
        response.AddHeader("Accept-Ranges", "bytes");
        if (wasRanged)
            response.AddHeader("Content-Range", $"bytes {start}-{end}/{total}");

        return end;
    }

    /// <summary>Copies up to <paramref name="length"/> bytes. False when the client closed its connection (a skip or seek, routine for players), returned rather than thrown because every throw is slow under a debugger.</summary>
    public static async Task<bool> CopyAsync(Stream source, Stream destination, long length)
    {
        var buffer = new byte[81920];
        while (length > 0)
        {
            var read = await source.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, length))).ConfigureAwait(false);
            if (read <= 0)
                return true;

            try
            {
                await destination.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
            }
            catch (Exception)
            {
                return false;
            }

            length -= read;
        }

        return true;
    }
}
