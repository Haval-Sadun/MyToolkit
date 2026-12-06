using System.ComponentModel;

namespace MyToolkit.Gestures;

/// <summary>Waits for a view-model property to change, with a timeout: a swipe that commits a command must not slide the new content in before the model has it.</summary>
public static class PropertyChangeWait
{
    /// <summary>Returns at once when <paramref name="hasChanged"/> is already true, otherwise when <paramref name="propertyName"/> raises or the timeout passes.</summary>
    public static async Task UntilAsync(INotifyPropertyChanged source, string propertyName, Func<bool> hasChanged, int timeoutMilliseconds)
    {
        if (hasChanged())
            return;

        var changed = new TaskCompletionSource();
        using var timeout = new CancellationTokenSource();

        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == propertyName)
                changed.TrySetResult();
        }

        source.PropertyChanged += OnChanged;
        try
        {
            await Task.WhenAny(changed.Task, Task.Delay(timeoutMilliseconds, timeout.Token));
        }
        finally
        {
            source.PropertyChanged -= OnChanged;
            timeout.Cancel();
        }
    }
}
