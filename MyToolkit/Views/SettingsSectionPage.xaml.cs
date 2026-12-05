using MyToolkit.ViewModels;

namespace MyToolkit.Views;

/// <summary>A settings section as a pushed page. Built by <see cref="Services.Navigation.SettingsSectionNavigator"/>, which releases the view-model when the page is popped.</summary>
public partial class SettingsSectionPage : ToolkitPage
{
    public SettingsSectionPage(string title, View view, ToolkitViewModel viewModel, bool scrolls)
    {
        InitializeComponent();
        Scaffold.Title = title;
        Scaffold.Scrolls = scrolls;
        Scaffold.Body = view;
        BindingContext = viewModel;
    }
}
