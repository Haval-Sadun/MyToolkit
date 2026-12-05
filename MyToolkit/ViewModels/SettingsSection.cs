using Microsoft.Extensions.DependencyInjection;

namespace MyToolkit.ViewModels;

/// <summary>One screen of the settings: its view and view-model, and (with a <see cref="Glyph"/>) a row in the hub. A section is a small class marked <c>[Singleton(typeof(SettingsSection))]</c>; the hub and the navigator find it through the container, so a new section needs no edit anywhere else.</summary>
public abstract class SettingsSection
{
    /// <summary>The localization key of the screen's title.</summary>
    public abstract string TitleKey { get; }

    /// <summary>The view-model type, how other screens ask for this section (<c>OpenSectionAsync&lt;T&gt;</c>).</summary>
    public abstract Type ViewModelType { get; }

    /// <summary>The hub row's icon; null keeps the section out of the hub (reached from another screen).</summary>
    public virtual string? Glyph => null;

    /// <summary>Position in the hub, lowest first.</summary>
    public virtual int Order => 0;

    /// <summary>False: the view lays out and scrolls itself and fills the screen (a list).</summary>
    public virtual bool Scrolls => true;

    /// <summary>True: on a wide screen a tap shows the section beside the list. False: it opens on its own, like a page.</summary>
    public virtual bool SelectsInPane => true;

    /// <summary>The one line under the row's title; read again every time the hub shows.</summary>
    public virtual Task<string?> GetSummaryAsync() => Task.FromResult<string?>(null);

    public abstract ToolkitViewModel CreateViewModel(IServiceProvider services);

    public abstract View CreateView(ToolkitViewModel viewModel);

    protected static Task<string?> Text(string text) => Task.FromResult<string?>(text);
}

/// <summary>A section with a <typeparamref name="TView"/> bound to a <typeparamref name="TViewModel"/> built per open (outside the container, so it is released with its screen).</summary>
public abstract class SettingsSection<TView, TViewModel> : SettingsSection where TView : View, new() where TViewModel : ToolkitViewModel
{
    public override Type ViewModelType => typeof(TViewModel);

    public override ToolkitViewModel CreateViewModel(IServiceProvider services) => ActivatorUtilities.CreateInstance<TViewModel>(services);

    public override View CreateView(ToolkitViewModel viewModel) => new TView { BindingContext = viewModel };
}
