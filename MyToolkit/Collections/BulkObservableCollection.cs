using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace MyToolkit.Collections;

/// <summary>An <see cref="ObservableCollection{T}"/> that swaps its whole content with one change notification instead of one per item, so a list of hundreds lands in one layout pass and is complete at once.</summary>
/// <remarks>Platform-free.</remarks>
public sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
    /// <summary>Replaces everything with <paramref name="items"/>; raises a single Reset.</summary>
    public void ReplaceWith(IEnumerable<T> items)
    {
        // Materialized first: the source may be a query over this very collection.
        var next = items.ToList();
        CheckReentrancy();
        Items.Clear();
        foreach (var item in next)
            Items.Add(item);

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
