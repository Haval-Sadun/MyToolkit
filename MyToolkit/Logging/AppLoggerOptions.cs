namespace MyToolkit.Logging;

/// <summary>What an app can change about <c>AppLogger</c>: set <c>options.Logging</c> in <c>UseMyToolkit</c>. The defaults suit a phone app.</summary>
public sealed record AppLoggerOptions
{
    /// <summary>Recent lines kept in memory, DETAIL included (about 120 bytes each).</summary>
    public int MemoryLines { get; init; } = 500;

    /// <summary>How many of those are saved with each error, and with each warning the user noticed.</summary>
    public int LinesPerProblem { get; init; } = 50;

    /// <summary>Size of one rolling file (app.log, app.1.log, …).</summary>
    public long FileBytes { get; init; } = 1024 * 1024;

    /// <summary>How many rolling files are kept.</summary>
    public int FileCount { get; init; } = 3;

    /// <summary>Size limit of errors.log; the oldest entries go first.</summary>
    public long ErrorFileBytes { get; init; } = 512 * 1024;

    /// <summary>How long errors.log keeps an entry.</summary>
    public TimeSpan ErrorMaxAge { get; init; } = TimeSpan.FromDays(30);

    /// <summary>The same problem is written in full once per this time; repeats in between are only counted.</summary>
    public TimeSpan RepeatWindow { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Warnings starting with one of these also go to errors.log.</summary>
    public string[] PersistentWarnPrefixes { get; init; } = ["db.", "app.exit"];
}
