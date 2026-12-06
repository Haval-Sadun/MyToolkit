using MyToolkit.Logging;

namespace MyToolkit.Services.Updates;

/// <summary>Downloads a file to disk and survives a bad connection: a dropped or stalled transfer resumes from the bytes already saved (HTTP Range) and is retried with a growing pause. Platform-free.</summary>
/// <param name="http">Owned by the caller.</param>
/// <param name="maxAttempts">Tries before the failure is thrown.</param>
/// <param name="stallTimeout">A body read gets no HttpClient timeout, so a dead mobile connection would otherwise hang forever; this much silence counts as a drop.</param>
/// <param name="retryPause">The pause after attempt n is n times this.</param>
public sealed class ResumableDownloader(HttpClient http, AppLogger? logger = null, int maxAttempts = 5, TimeSpan? stallTimeout = null, TimeSpan? retryPause = null)
{
    private readonly TimeSpan _stallTimeout = stallTimeout ?? TimeSpan.FromSeconds(30);
    private readonly TimeSpan _retryPause = retryPause ?? TimeSpan.FromSeconds(2);

    /// <summary>Replaces any file at <paramref name="destination"/>: a leftover of an older download is never resumed onto.</summary>
    public async Task DownloadAsync(string url, string destination, CancellationToken cancellationToken)
    {
        await using var file = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
        var buffer = new byte[81920];

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                if (file.Length > 0)
                    request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(file.Length, null);

                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();

                // The server ignored the Range and sent the whole file again.
                if (file.Length > 0 && response.StatusCode != System.Net.HttpStatusCode.PartialContent)
                    file.SetLength(0);

                var expected = response.Content.Headers.ContentLength;
                var received = 0L;
                await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                while (true)
                {
                    stall.CancelAfter(_stallTimeout);
                    var read = await source.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
                    if (read == 0)
                        break;

                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    received += read;
                }

                if (expected is { } length && received < length)
                    throw new IOException($"Connection closed after {received} of {length} bytes.");

                return;
            }
            catch (Exception ex) when (attempt < maxAttempts && !cancellationToken.IsCancellationRequested && ex is HttpRequestException or IOException or OperationCanceledException)
            {
                logger?.LogWarningEvent("download.interrupted", ("bytes", file.Length), ("attempt", attempt), ("max", maxAttempts), ("error", LogEvents.Describe(ex)));
                await Task.Delay(_retryPause * attempt, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
