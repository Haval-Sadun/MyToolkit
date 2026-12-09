using Microsoft.Maui.Controls.Handlers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MyToolkit.Services.Navigation;

namespace MyToolkit.Platforms.Windows;

/// <summary>WinUI raises SelectionChanged only when the tab changes, so MAUI never sees a tap on the tab already showing; ItemInvoked does fire, and pops that tab back to its root.</summary>
public sealed class ToolkitShellItemHandler : ShellItemHandler
{
    private NavigationView? _tabs;

    protected override void ConnectHandler(FrameworkElement platformView)
    {
        base.ConnectHandler(platformView);
        if (platformView is not NavigationView tabs)
            return;

        _tabs = tabs;
        tabs.ItemInvoked += OnItemInvoked;
    }

    protected override void DisconnectHandler(FrameworkElement platformView)
    {
        if (_tabs is not null)
        {
            _tabs.ItemInvoked -= OnItemInvoked;
            _tabs = null;
        }

        base.DisconnectHandler(platformView);
    }

    private static async void OnItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        // InvokedItem is the tab's title, not its view-model, so compare the tab containers instead.
        var selected = sender.SelectedItem;
        var container = args.InvokedItemContainer;
        var isCurrent = selected is not null && container is not null && (ReferenceEquals(container, sender.ContainerFromMenuItem(selected)) || ReferenceEquals(container.DataContext, selected));
        if (!isCurrent || MainShell.Current?.Navigation.NavigationStack.Count is not > 1)
            return;

        await Navigator.PopToRootAsync();
    }
}
