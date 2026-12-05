using MyToolkit.Logging;

namespace MyToolkit.Collections;

/// <summary>Fills a list a few items at a time, giving the UI thread back between batches, so a long list lands without freezing the screen: the first batch is in at once, the rest follow as the thread frees up.</summary>
/// <remarks>Platform-free.</remarks>
public static class BatchedFill
{
    /// <summary>Adds <paramref name="items"/> to <paramref name="target"/>, <paramref name="batch"/> at a time. Stops quietly (the rest is dropped) once <paramref name="token"/> is cancelled: the list was replaced meanwhile.</summary>
    public static async Task AddAsync<T>(ICollection<T> target, IEnumerable<T> items, int batch, CancellationToken token)
    {
        var added = 0;
        foreach (var item in items)
        {
            if (token.IsCancellationRequested)
                return;

            target.Add(item);
            if (++added % batch == 0)
            {
                CrashTrail.Default.Mark("fill", $"batch {added}");
                await Task.Delay(1, CancellationToken.None).ConfigureAwait(true);
            }
        }
    }
}
