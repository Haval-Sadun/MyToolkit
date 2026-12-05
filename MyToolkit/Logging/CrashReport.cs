using System.Text;
using MyToolkit.Diagnostics;

namespace MyToolkit.Logging;

/// <summary>Builds the text of a report about a session that did not end cleanly, and keeps only the newest report files.</summary>
/// <remarks>Platform-free; the facts (Windows crash event, dump file) are gathered by the platform code and passed in.</remarks>
public static class CrashReport
{
    /// <summary>The report text: what is known about the crash, then the last steps of the trail, then the end of the previous session log.</summary>
    public static string Compose(string appVersion, DateTime sessionStartedUtc, IReadOnlyList<string> facts, IReadOnlyList<string> trailTail, IReadOnlyList<string> logTail)
    {
        var text = new StringBuilder();
        text.AppendLine($"{AppIdentity.Name} crash report");
        text.AppendLine($"app version: {appVersion}");
        text.AppendLine($"previous session started (UTC): {sessionStartedUtc:yyyy-MM-dd HH:mm:ss}");
        text.AppendLine();
        text.AppendLine("== what is known ==");
        foreach (var fact in facts)
            text.AppendLine(fact);

        text.AppendLine();
        text.AppendLine($"== last {trailTail.Count} steps (crash-trail.log; ms thread area message) ==");
        foreach (var line in trailTail)
            text.AppendLine(line);

        text.AppendLine();
        text.AppendLine($"== last {logTail.Count} lines of app.log ==");
        foreach (var line in logTail)
            text.AppendLine(line);

        return text.ToString();
    }

    /// <summary>Deletes all but the <paramref name="keep"/> newest <c>crash-report-*.txt</c> in <paramref name="folder"/>.</summary>
    public static void Prune(string folder, int keep)
    {
        try
        {
            foreach (var old in new DirectoryInfo(folder).GetFiles("crash-report-*.txt").OrderByDescending(file => file.LastWriteTimeUtc).Skip(keep))
                old.Delete();
        }
        catch (Exception)
        {
            // Reports pile up at worst.
        }
    }

    /// <summary>The newest file in <paramref name="folder"/> matching <paramref name="pattern"/> as "path (size KB, time)", or null.</summary>
    public static string? NewestFile(string folder, string pattern)
    {
        try
        {
            var file = new DirectoryInfo(folder).GetFiles(pattern).OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            return file is null ? null : $"{file.FullName} ({file.Length / 1024} KB, {file.LastWriteTime:yyyy-MM-dd HH:mm:ss})";
        }
        catch (Exception)
        {
            return null;
        }
    }
}
