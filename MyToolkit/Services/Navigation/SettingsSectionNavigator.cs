using MyToolkit.Controls;
using MyToolkit.Localization;
using MyToolkit.ViewModels;
using MyToolkit.Views;

namespace MyToolkit.Services.Navigation;

/// <summary>Opens each <see cref="SettingsSection"/>: in the settings hub's detail pane while the hub shows wide, else as a <see cref="SettingsSectionPage"/>. Sections come from the container, so a new one needs no method here.</summary>
/// <remarks>Registered by <c>UseMyToolkit</c>; the hub page attaches its pane while it is on screen.</remarks>
public sealed class SettingsSectionNavigator(IServiceProvider services, IEnumerable<SettingsSection> sections)
{
    // Weak: this navigator lives for the whole app, the hub page does not.
    private WeakReference<MasterDetailView>? _pane;

    /// <summary>The settings hub tells where its detail pane is while it is the page on screen: the deeper pages then open there, beside the list, instead of covering it.</summary>
    public void AttachPane(MasterDetailView pane) => _pane = new WeakReference<MasterDetailView>(pane);

    public void DetachPane(MasterDetailView pane)
    {
        if (_pane is not null && _pane.TryGetTarget(out var current) && current == pane)
            _pane = null;
    }

    /// <summary>The section whose view-model is <typeparamref name="TViewModel"/>, in the detail pane when the hub shows wide, else as a page pushed over the current one.</summary>
    public Task OpenSectionAsync<TViewModel>() where TViewModel : ToolkitViewModel => OpenSectionAsync(sections.Single(section => section.ViewModelType == typeof(TViewModel)));

    public async Task OpenSectionAsync(SettingsSection section)
    {
        var viewModel = section.CreateViewModel(services);
        var title = Localizer.Get(section.TitleKey);

        if (_pane is not null && _pane.TryGetTarget(out var pane) && pane.IsWide)
        {
            pane.Push(new DetailPane(title, section.CreateView(viewModel), viewModel, section.Scrolls));
            return;
        }

        var page = new SettingsSectionPage(title, section.CreateView(viewModel), viewModel, section.Scrolls);
        await TransientPageNavigation.PushAsync(page);
    }
}
