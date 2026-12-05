using Microsoft.Maui.Controls.Handlers;
using MyToolkit.Services.Navigation;

namespace MyToolkit.Platforms.Android;

/// <summary>MAUI leaves a tap on the tab already showing to the app; this pops that tab back to its root.</summary>
public sealed class ToolkitShellItemHandler : ShellItemHandler
{
    protected override void OnTabReselected(ShellSection shellSection)
    {
        if (shellSection.Navigation.NavigationStack.Count > 1)
            _ = Navigator.PopToRootAsync();
    }
}
