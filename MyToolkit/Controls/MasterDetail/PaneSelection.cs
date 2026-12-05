using CommunityToolkit.Mvvm.ComponentModel;

namespace MyToolkit.Controls;

/// <summary>Which item of a master list is open in the detail pane (none, or one key): set when it opens, cleared when its screen closes.</summary>
/// <remarks>Platform-free; derive per page to add named flags for the list to bind to.</remarks>
public class PaneSelection<TKey> : ObservableObject where TKey : struct, IEquatable<TKey>
{
    public TKey? Current { get; private set; }

    public bool IsSelected(TKey key) => Current is { } current && current.Equals(key);

    public void Set(TKey key)
    {
        Current = key;
        Changed();
    }

    public void Clear()
    {
        if (Current is null)
            return;

        Current = null;
        Changed();
    }

    /// <summary>Called after every change, so a derived class can raise its own flags.</summary>
    protected virtual void OnChanged()
    {
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(Current));
        OnChanged();
    }
}
