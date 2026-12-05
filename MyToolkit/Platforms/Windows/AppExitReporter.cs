using System.Diagnostics;
using System.Xml.Linq;
using MyToolkit.Diagnostics;
using MyToolkit.Logging;
using MyToolkit.Services;

namespace MyToolkit.Platforms.Windows;

/// <summary>Logs why the previous process died: a marker file left behind means no clean exit, and Windows' own crash event names the faulting module and code. A crash also gets a <c>crash-report-*.txt</c> in the log folder with the native stack read from Windows' dump (in <c>%LOCALAPPDATA%\CrashDumps</c> or <c>%LOCALAPPDATA%\{exe name}CrashDumps</c>).</summary>
public static class AppExitReporter
{
    private const string DefaultNoDumpHint = "no crash dump was written: turn on Windows Error Reporting LocalDumps for the app (an elevated registry change)";

    private static IReadOnlyList<string>? _previousLogTail;
    private static Func<IEnumerable<string>>? _extraFacts;
    private static string _noDumpHint = DefaultNoDumpHint;

    private static string MarkerPath => Path.Combine(FileSystem.AppDataDirectory, "session.running");

    // The process's own file name: what Windows names its crash event and dumps after.
    private static string ExeName => Path.GetFileName(Environment.ProcessPath) is { Length: > 0 } name ? name : AppIdentity.Name + ".exe";

    /// <summary>Call once at startup, off the UI thread: reports the last session if it didn't end cleanly, then marks this one as running. <paramref name="extraFacts"/> adds the app's own lines to a crash report; <paramref name="noDumpHint"/> says how to get a dump when none was written. Never throws.</summary>
    public static void Report(AppLogger logger, Func<IEnumerable<string>>? extraFacts = null, string? noDumpHint = null)
    {
        try
        {
            _extraFacts = extraFacts;
            _noDumpHint = noDumpHint ?? DefaultNoDumpHint;
            if (File.Exists(MarkerPath))
                LogPreviousExit(logger, File.GetLastWriteTimeUtc(MarkerPath));

            File.WriteAllText(MarkerPath, Environment.ProcessId.ToString());

            // Any normal exit (window close, tray Exit, restart) runs this; a crash or a kill does not, which is exactly the difference the next launch reports.
            AppDomain.CurrentDomain.ProcessExit += (_, _) => MarkCleanExit();
        }
        catch
        {
            // Diagnostics only — never block startup.
        }
    }

    /// <summary>Call on a normal window close so the next launch doesn't report a crash.</summary>
    public static void MarkCleanExit()
    {
        try
        {
            File.Delete(MarkerPath);
        }
        catch
        {
            // Worst case the next launch logs a false "unclean exit".
        }
    }

    private static void LogPreviousExit(AppLogger logger, DateTime startedUtc)
    {
        var crash = FindCrashEvent(startedUtc);
        if (crash is null)
        {
            // Windows writes its crash event a little after the process died: report now, then look once more.
            logger.LogWarningEvent("app.exit", ("reason", "UNCLEAN"), ("description", "no clean shutdown and no Windows crash event yet (killed, power loss, tray exit, or the event is still being written)"));
            var stamp = DateTime.Now;
            WriteCrashReport(logger, startedUtc, null, stamp, null, announce: true);
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
                if (FindCrashEvent(startedUtc) is { } late)
                {
                    logger.LogWarningEvent("app.exit", ("reason", "CRASH"), ("at", late.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")), ("module", late.Module), ("code", late.Code), ("offset", late.Offset), ("description", Describe(late.Code)), ("found", "late"));
                    WriteCrashReport(logger, startedUtc, late, stamp, null, announce: true);
                    await LogNativeStackAsync(logger, startedUtc, late, stamp).ConfigureAwait(false);
                }
            });
            return;
        }

        var reportStamp = DateTime.Now;
        logger.LogWarningEvent("app.exit", ("reason", "CRASH"), ("at", crash.Value.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")), ("module", crash.Value.Module), ("code", crash.Value.Code), ("offset", crash.Value.Offset), ("description", Describe(crash.Value.Code)));
        WriteCrashReport(logger, startedUtc, crash, reportStamp, null, announce: true);
        _ = Task.Run(() => LogNativeStackAsync(logger, startedUtc, crash.Value, reportStamp));
    }

    // Windows writes the dump a few seconds after the crash, and the next launch can be faster than that: wait for it, and for it to stop growing.
    private static readonly TimeSpan DumpWait = TimeSpan.FromSeconds(90);

    // The native stack of the crash, read out of Windows' own dump: one line in the log (and errors.log), the full list in the crash report. Never throws.
    private static async Task LogNativeStackAsync(AppLogger logger, DateTime startedUtc, (DateTime At, string Module, string Code, string Offset) crash, DateTime stamp)
    {
        try
        {
            var dump = await WaitForDumpAsync(crash.At).ConfigureAwait(false);
            if (dump is null)
            {
                logger.LogWarningEvent("app.exit.stack", ("dump", "none"), ("hint", _noDumpHint));
                return;
            }

            var summary = MiniDumpReader.TryRead(dump);
            if (summary is null)
            {
                logger.LogWarningEvent("app.exit.stack", ("dump", Path.GetFileName(dump)), ("error", "the dump could not be read"));
                return;
            }

            // The first frames are the heap's own failure machinery; the ones that name the code that was running come after them.
            var callers = summary.Frames.Where(frame => !frame.StartsWith("ntdll.dll", StringComparison.OrdinalIgnoreCase)).Take(16).ToList();
            logger.LogWarningEvent("app.exit.stack", ("dump", Path.GetFileName(dump)), ("code", $"0x{summary.ExceptionCode:X8}"), ("thread", $"0x{summary.ThreadId:X}"), ("fault", summary.Frames.FirstOrDefault() ?? "unknown"), ("callers", string.Join(" < ", callers)));

            var lines = summary.Frames.Select((frame, index) => $"  #{index} {frame}").ToList();
            WriteCrashReport(logger, startedUtc, crash, stamp, lines, announce: false);
        }
        catch (Exception)
        {
            // Diagnostics only.
        }
    }

    private static async Task<string?> WaitForDumpAsync(DateTime crashUtc)
    {
        var folders = new[]
        {
            Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? string.Empty, "CrashDumps"),
            Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? string.Empty, Path.GetFileNameWithoutExtension(ExeName) + "CrashDumps"),
        };

        long lastSize = -1;
        var until = DateTime.UtcNow + DumpWait;
        while (DateTime.UtcNow < until)
        {
            var newest = folders
                .Where(Directory.Exists)
                .SelectMany(folder => new DirectoryInfo(folder).GetFiles(ExeName + "*.dmp"))
                .Where(file => file.LastWriteTimeUtc >= crashUtc.AddSeconds(-10))
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .FirstOrDefault();

            if (newest is not null)
            {
                // The same size twice in a row: Windows is done writing it.
                if (newest.Length == lastSize)
                    return newest.FullName;

                lastSize = newest.Length;
            }

            await Task.Delay(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        }

        return null;
    }

    // One text file with everything known about the last session's end, so it can be sent back as it is. Never throws.
    private static void WriteCrashReport(AppLogger logger, DateTime startedUtc, (DateTime At, string Module, string Code, string Offset)? crash, DateTime stamp, IReadOnlyList<string>? nativeStack, bool announce)
    {
        try
        {
            var facts = new List<string> { crash is { } c ? $"windows crash event: module={c.Module} code={c.Code} offset={c.Offset} ({Describe(c.Code)}) at {c.At.ToLocalTime():yyyy-MM-dd HH:mm:ss}" : "no Windows crash event (killed, power loss or tray exit)" };
            var dumps = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? string.Empty, "CrashDumps");
            facts.Add("newest dump: " + (CrashReport.NewestFile(dumps, ExeName + ".*.dmp") ?? "none found in " + dumps));
            if (nativeStack is { Count: > 0 })
            {
                facts.Add("native stack of the crashing thread, read from that dump (frames are module+offset; the first ones are the heap's own failure code, the callers follow):");
                facts.AddRange(nativeStack);
            }

            facts.Add("session id of the new run: " + Environment.ProcessId);
            facts.Add("experiments of the new run: " + (Experiments.Enabled.Count == 0 ? "none" : string.Join(",", Experiments.Enabled)));
            if (_extraFacts is { } extra)
                facts.AddRange(extra());

            // Taken once, at the first write: a later write (with the native stack) would otherwise show the new session's lines.
            var logTail = _previousLogTail ??= CrashTrail.Tail(Path.Combine(logger.LogDirectory, "app.log"), 40);
            var trailTail = CrashTrail.Default.PreviousTail.TakeLast(40).ToList();
            var text = CrashReport.Compose(AppInfo.Current.VersionString, startedUtc, facts, trailTail, logTail);
            var file = Path.Combine(logger.LogDirectory, $"crash-report-{stamp:yyyyMMdd-HHmmss}.txt");
            File.WriteAllText(file, text);
            CrashReport.Prune(logger.LogDirectory, 5);

            if (announce)
                logger.LogWarningEvent("crash.previous", ("report", file), ("dump", facts[1]), ("trail_last", trailTail.LastOrDefault() ?? "none"), ("code", crash?.Code ?? "none"), ("module", crash?.Module ?? "none"));
        }
        catch
        {
            // Diagnostics only.
        }
    }

    // Event 1000 "Application Error": Data[0]=app, [3]=faulting module, [6]=exception code, [7]=offset. XML, so it works in any Windows language.
    private static (DateTime At, string Module, string Code, string Offset)? FindCrashEvent(DateTime sinceUtc)
    {
        var query = "*[System[Provider[@Name='Application Error'] and (EventID=1000)]]";
        var info = new ProcessStartInfo("wevtutil", $"qe Application /q:\"{query}\" /c:10 /rd:true /f:xml") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        using var process = Process.Start(info);
        if (process is null)
            return null;

        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(5000))
            return null;

        var ns = XNamespace.Get("http://schemas.microsoft.com/win/2004/08/events/event");
        var events = XDocument.Parse($"<r>{output}</r>").Root!.Elements(ns + "Event");
        foreach (var e in events)
        {
            var data = e.Element(ns + "EventData")?.Elements(ns + "Data").Select(d => d.Value).ToList();
            var at = DateTime.Parse(e.Element(ns + "System")!.Element(ns + "TimeCreated")!.Attribute("SystemTime")!.Value, null, System.Globalization.DateTimeStyles.AdjustToUniversal);
            if (data is null || data.Count < 8 || !data[0].Equals(ExeName, StringComparison.OrdinalIgnoreCase) || at < sinceUtc)
                continue;

            return (at, data[3], data[6], data[7]);
        }

        return null;
    }

    private static string Describe(string code) => code.ToLowerInvariant() switch
    {
        "0xc000027b" => "WinUI stowed exception (fail-fast inside the XAML runtime)",
        "0xc0000005" => "access violation",
        "0xc00000fd" => "stack overflow",
        "0xe0434352" => "unhandled .NET exception",
        "0xc0000409" => "fail-fast (stack buffer overrun or __fastfail)",
        _ => "see Windows Event Viewer, Application Error",
    };
}
