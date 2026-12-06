using System.ComponentModel;
using MyToolkit.Controls;
using MyToolkit.Services.Navigation;
using MyToolkit.ViewModels;

namespace MyToolkit.Views;

/// <summary>Base of a settings hub page. Its list is the master of a <see cref="MasterDetailView"/>: narrow, a tap opens a section's page; wide, the selected section's view shows beside the list, and the screens it opens show there too.</summary>
/// <remarks>The derived XAML page holds the list and the pane and returns the pane from <see cref="Pane"/>; set the binding context after InitializeComponent.</remarks>
public abstract class SettingsHubPage : ToolkitPage
{
    private readonly SettingsHubViewModel _viewModel;
    private readonly SettingsSectionNavigator _navigator;
    private readonly IServiceProvider _services;

    protected SettingsHubPage(SettingsHubViewModel viewModel, SettingsSectionNavigator navigator, IServiceProvider services)
    {
        _viewModel = viewModel;
        _navigator = navigator;
        _services = services;
    }

    /// <summary>The page's master-detail pane.</summary>
    protected abstract MasterDetailView Pane { get; }

    // The page is transient and goes with its view-model, but the subscription and the navigator's pointer are released at once rather than left to the collector.
    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        if (args.NewHandler is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            return;
        }

        _navigator.DetachPane(Pane);
    }

    // Only while this page is the one on screen do deeper pages open in its pane.
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _navigator.AttachPane(Pane);
    }

    protected override void OnDisappearing()
    {
        _navigator.DetachPane(Pane);
        base.OnDisappearing();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsHubViewModel.IsWide) or nameof(SettingsHubViewModel.Selected) && _viewModel.IsWide)
            Pane.ShowRoot(Create(_viewModel.Selected));
    }

    private DetailPane Create(SettingsSection section)
    {
        var viewModel = section.CreateViewModel(_services);
        return new DetailPane(_viewModel.SelectedTitle, section.CreateView(viewModel), viewModel, section.Scrolls);
    }
}
