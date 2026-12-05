namespace MyToolkit.Services.Navigation;

/// <summary>The main window's Shell. Not <c>Shell.Current</c>: with a second window open (a floating player, say) that cannot tell which one is meant and throws.</summary>
public static class MainShell
{
    public static Shell? Current => Application.Current?.Windows.Select(window => window.Page).OfType<Shell>().FirstOrDefault();
}
