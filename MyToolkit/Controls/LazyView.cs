using MyToolkit.Logging;

namespace MyToolkit.Controls;

/// <summary>Builds its content from a template only while <see cref="IsActive"/> is true and drops it when it is not, so a layout half that is not in use (the narrow column on a wide window) costs no views and no image loads.</summary>
/// <remarks>The content inherits the binding context.</remarks>
public sealed class LazyView : ContentView
{
    public static readonly BindableProperty IsActiveProperty = BindableProperty.Create(nameof(IsActive), typeof(bool), typeof(LazyView), false, propertyChanged: (b, _, _) => ((LazyView)b).Rebuild());

    public static readonly BindableProperty TemplateProperty = BindableProperty.Create(nameof(Template), typeof(DataTemplate), typeof(LazyView), null, propertyChanged: (b, _, _) => ((LazyView)b).Rebuild());

    // The property-changed hook does not run for the default (idle) value, so start idle explicitly.
    public LazyView() => Rebuild();

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public DataTemplate? Template
    {
        get => (DataTemplate?)GetValue(TemplateProperty);
        set => SetValue(TemplateProperty, value);
    }

    private DataTemplate? _builtFrom;

    // Hidden and input-transparent when idle: an empty view stacked over its sibling would swallow the sibling's taps. The content changes in the next turn when the view is on screen: a binding can flip IsActive during a layout pass, and the tree must not change under it.
    private void Rebuild()
    {
        IsVisible = IsActive;
        InputTransparent = !IsActive;
        if (Handler is null || Dispatcher is null)
        {
            Apply();
            return;
        }

        Dispatcher.Dispatch(Apply);
    }

    private void Apply()
    {
        if (IsActive && Template is { } template)
        {
            if (Content is not null && ReferenceEquals(_builtFrom, template))
                return;

            CrashTrail.Default.Mark("lazy", "activate");
            _builtFrom = template;
            Content = template.CreateContent() as View;
            return;
        }

        if (Content is null)
            return;

        CrashTrail.Default.Mark("lazy", "deactivate");
        _builtFrom = null;
        Content = null;
    }
}
