using MyToolkit.Services.Navigation;
using MyToolkit.ViewModels;

namespace MyToolkit.Views;

public partial class ErrorReportPage : ToolkitPage
{
    protected override bool DisposeViewModelOnPop => true;

    public ErrorReportPage(ErrorReportViewModel vm)
    {
        InitializeComponent();
        BindingContext = vm;
    }

    // Navigator guards against a double tap and never throws.
    private async void OnCloseClicked(object? sender, EventArgs e)
        => await Navigator.PopModalAsync();
}
