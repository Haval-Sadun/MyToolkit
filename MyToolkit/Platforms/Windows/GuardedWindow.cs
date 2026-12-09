using System.Reflection;
using Microsoft.Maui.Controls;

namespace MyToolkit.Platforms.Windows;

/// <summary>MAUI throws on a repeated Activated/Deactivated; WinUI sends both when windows swap (floating player), so repeats are dropped.</summary>
public sealed class GuardedWindow : Microsoft.Maui.Controls.Window, IWindow
{
    private static readonly Action<Microsoft.Maui.Controls.Window> _activated = Bind("Microsoft.Maui.IWindow.Activated");
    private static readonly Action<Microsoft.Maui.Controls.Window> _deactivated = Bind("Microsoft.Maui.IWindow.Deactivated");

    public GuardedWindow(Page page) : base(page)
    {
    }

    void IWindow.Activated()
    {
        if (IsActivated)
            return;

        _activated(this);
    }

    void IWindow.Deactivated()
    {
        if (!IsActivated)
            return;

        _deactivated(this);
    }

    // Open delegate over Window's own explicit implementation (a plain cast would loop back here).
    private static Action<Microsoft.Maui.Controls.Window> Bind(string name)
    {
        var method = typeof(Microsoft.Maui.Controls.Window).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        return method.CreateDelegate<Action<Microsoft.Maui.Controls.Window>>();
    }
}
