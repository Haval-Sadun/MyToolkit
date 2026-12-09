using MyToolkit.Logging;
using MyToolkit.Services;

namespace MyToolkit.Platforms.Windows;

/// <summary>WinUI-internal failures fail-fast past .NET's handlers: log them first, and let two harmless ones pass. Hooked by UseMyToolkit.</summary>
internal static class WinUIUnhandled
{
    internal static void Handle(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        // A callback firing while the window closes finds the container already disposed; the exit just finishes.
        var closing = e.Exception is ObjectDisposedException { ObjectName: "IServiceProvider" };

        // Shell throws this when a tab is tapped while another navigation runs; the tap is lost, the app is fine.
        var shellBusy = e.Exception is InvalidOperationException && e.Exception.Message.Contains("Pending Navigations still processing", StringComparison.Ordinal);
        var survives = closing || shellBusy;
        e.Handled = survives;

        var logger = ServiceHelper.GetSafe<AppLogger>();
        CrashTrail.Default.Mark("unhandled", $"WinUI survives={survives} {e.Exception.GetType().Name}: {e.Message}");

        // Survivable ones are noise, not errors: one line, no ERROR block with a stack.
        if (survives)
            logger?.LogInfo($"app.unhandled_ignored source=WinUI kind={(closing ? "closing" : "shell_busy")} exception={e.Exception.GetType().Name}");
        else
            logger?.LogException(e.Exception, $"app.unhandled source=WinUI terminating=true message={e.Message}");

        if (!survives && CrashTrail.Default.Path is { } trailPath)
            logger?.LogWarning("trail.last " + string.Join(" | ", CrashTrail.Tail(trailPath, 25)));

        logger?.Flush(TimeSpan.FromSeconds(2));
    }
}
