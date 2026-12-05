using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using MyToolkit.Diagnostics;
using MyToolkit.Logging;
using MyToolkit.Services;

namespace MyToolkit.Hosting;

/// <summary>Runs once the container exists: opens the crash trail in the log folder and logs which experiment switches are on.</summary>
internal sealed class DiagnosticsStartup(bool crashTrail) : IMauiInitializeService
{
    public void Initialize(IServiceProvider services)
    {
        var logger = services.GetRequiredService<AppLogger>();

        // Cheap (capped file, one line per step), so on unless the environment variable turns it off.
        if (crashTrail)
        {
            CrashTrail.Default.Enabled = AppIdentity.EnvironmentVariable("TRAIL") != "0";
            CrashTrail.Default.Open(Path.Combine(logger.LogDirectory, "crash-trail.log"));
        }

        foreach (var experiment in Experiments.Enabled)
            logger.LogEvent("experiment.enabled", ("name", experiment));
    }
}
