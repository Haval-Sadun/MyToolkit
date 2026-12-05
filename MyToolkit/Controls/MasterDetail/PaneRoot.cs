using MyToolkit.Logging;

namespace MyToolkit.Controls;

/// <summary>A pane root view, built anew from a template each time the pane puts it on screen (it leaves the tree while a screen is pushed over it), so no stale gesture or behavior state survives the move.</summary>
public sealed class PaneRoot : ContentView
{
    public required DataTemplate Template { get; init; }

    protected override void OnParentSet()
    {
        base.OnParentSet();
        if (Parent is null)
        {
            CrashTrail.Default.Mark("root", "detach");
            Content = null;
            return;
        }

        var started = Perf.Start();
        Content = Template.CreateContent() as View;
        CrashTrail.Default.Mark("root", $"attach built in {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms");
        Perf.Stop("root_build", started);
    }
}
