using System.ComponentModel;
using MyToolkit.Logging;
using MyToolkit.ViewModels;

namespace MyToolkit.Controls;

/// <summary>The view-model a detail-pane screen is registered with: forwards the lifecycle and busy state to the screen own view-model (each OnAppearing paired with one OnDisappearing, so a handler is never added twice) and tells its owner when the pane lets go of it.</summary>
public sealed class PaneScope : ToolkitViewModel
{
    private readonly ToolkitViewModel? _inner;
    private readonly Action? _closed;
    private bool _appeared;

    public PaneScope(ToolkitViewModel? inner, Action? closed)
    {
        _inner = inner;
        _closed = closed;
        if (inner is null)
            return;

        IsBusy = inner.IsBusy;
        inner.PropertyChanged += OnInnerPropertyChanged;
    }

    /// <summary>The pane showing this screen; set when it is pushed.</summary>
    public MasterDetailView? Owner { get; set; }

    public bool IsDisposed { get; private set; }

    public override void OnAppearing()
    {
        if (_appeared || IsDisposed)
            return;

        _appeared = true;
        _inner?.OnAppearing();
    }

    public override void OnDisappearing()
    {
        if (!_appeared)
            return;

        _appeared = false;
        _inner?.OnDisappearing();
    }

    public override void Dispose()
    {
        CrashTrail.Default.Mark("scope", "dispose");
        OnDisappearing();
        IsDisposed = true;
        Owner = null;
        if (_inner is not null)
        {
            _inner.PropertyChanged -= OnInnerPropertyChanged;
            _inner.Dispose();
        }

        _closed?.Invoke();
        base.Dispose();
    }

    private void OnInnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IsBusy) && _inner is not null)
            IsBusy = _inner.IsBusy;
    }
}
