namespace MyToolkit.Collections;

/// <summary>A list that does not keep its items alive: dead entries are dropped whenever it is read or changed.</summary>
/// <remarks>Platform-free; for a long-lived service that tracks short-lived views.</remarks>
public sealed class WeakList<T> where T : class
{
    private readonly List<WeakReference<T>> _items = [];

    public int Count => Alive().Count;

    /// <summary>Adds the item once.</summary>
    public void Add(T item)
    {
        Remove(item);
        _items.Add(new WeakReference<T>(item));
    }

    public void Remove(T item) => _items.RemoveAll(entry => !entry.TryGetTarget(out var current) || ReferenceEquals(current, item));

    /// <summary>The live items, oldest first; a snapshot, so the caller may add or remove while looping.</summary>
    public List<T> Alive()
    {
        _items.RemoveAll(entry => !entry.TryGetTarget(out _));
        var alive = new List<T>(_items.Count);
        foreach (var entry in _items)
        {
            if (entry.TryGetTarget(out var item))
                alive.Add(item);
        }

        return alive;
    }

    /// <summary>Drops the items the predicate rejects (for example disposed ones).</summary>
    public void RemoveWhere(Func<T, bool> predicate) => _items.RemoveAll(entry => !entry.TryGetTarget(out var item) || predicate(item));
}
