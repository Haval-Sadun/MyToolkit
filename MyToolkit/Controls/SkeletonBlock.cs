using System.ComponentModel;
using MyToolkit.Theme;

namespace MyToolkit.Controls;

/// <summary>A grey placeholder block that pulses softly while real content loads — a skeleton in the shape of what is coming, instead of a lone spinner on an empty screen.</summary>
/// <remarks>The pulse runs only while the block is on screen: it stops when the block is removed or hidden (itself or a container) or its page is covered or on another tab, so a finished load leaves no animation running. Generic, no app types.</remarks>
public sealed class SkeletonBlock : BoxView
{
    private const string PulseName = "skeleton-pulse";
    private const uint PulseLength = 1400;

    // The hidden ancestor, or the page not on screen, we wait on to restart the pulse.
    private VisualElement? _watched;

    public SkeletonBlock()
    {
        CornerRadius = 8;
        InputTransparent = true;
        ThemeColors.Set(this, ColorProperty, "SurfaceContainerHigh");

        // Not the handler: a block removed from its layout keeps it, and pulsed forever.
        Loaded += (_, _) => UpdatePulse();
        Unloaded += (_, _) => UpdatePulse();
    }

    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        UpdatePulse();
    }

    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == IsVisibleProperty.PropertyName)
            UpdatePulse();
    }

    private void UpdatePulse()
    {
        if (Handler is null || !IsLoaded || !IsVisible)
        {
            Unwatch();
            this.AbortAnimation(PulseName);
            Opacity = 1;
            return;
        }

        if (HiddenAncestor() is { } hidden)
        {
            Watch(hidden);
            this.AbortAnimation(PulseName);
            Opacity = 1;
            return;
        }

        Unwatch();
        if (this.AnimationIsRunning(PulseName))
            return;

        var pulse = new Animation
        {
            { 0, 0.5, new Animation(value => Opacity = value, 0.5, 1, Easing.SinInOut) },
            { 0.5, 1, new Animation(value => Opacity = value, 1, 0.5, Easing.SinInOut) },
        };
        pulse.Commit(this, PulseName, length: PulseLength, repeat: OnCycleEnd);
    }

    // Once per cycle: a container or the page went off screen after the pulse began, so stop and wait for it to show again.
    private bool OnCycleEnd()
    {
        if ((HiddenAncestor() ?? PageOffScreen()) is not { } hidden)
            return true;

        Watch(hidden);
        Dispatcher.Dispatch(() => Opacity = 1);
        return false;
    }

    private VisualElement? HiddenAncestor()
    {
        for (var parent = Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is VisualElement { IsVisible: false } hidden)
                return hidden;
        }

        return null;
    }

    // The block's Shell page while another page or tab is showing; null for a block outside Shell (a sheet, the player).
    private Page? PageOffScreen()
    {
        Page? page = null;
        for (var parent = Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is Shell shell)
                return page is not null && shell.CurrentPage != page ? page : null;

            if (page is null && parent is Page found)
                page = found;
        }

        return null;
    }

    private void Watch(VisualElement element)
    {
        if (_watched == element)
            return;

        Unwatch();
        _watched = element;
        element.PropertyChanged += OnAncestorChanged;
        if (element is Page page)
            page.Appearing += OnPageAppearing;
    }

    private void Unwatch()
    {
        if (_watched is null)
            return;

        _watched.PropertyChanged -= OnAncestorChanged;
        if (_watched is Page page)
            page.Appearing -= OnPageAppearing;

        _watched = null;
    }

    private void OnPageAppearing(object? sender, EventArgs e) => UpdatePulse();

    private void OnAncestorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == IsVisibleProperty.PropertyName)
            UpdatePulse();
    }
}
