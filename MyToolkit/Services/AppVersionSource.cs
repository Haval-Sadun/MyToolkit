namespace MyToolkit.Services;

/// <summary>The running app's version for logs, exports and the updater. On Windows it is the exe's own product version, because AppInfo reads a generated manifest version that an incremental release build can leave at the previous number (the updater then kept offering the installed version); an app can still supply its own source.</summary>
public static class AppVersionSource
{
    /// <summary>Set once at startup, before the logger is created.</summary>
    public static Func<string?>? Override { get; set; }

    public static string Current
    {
        get
        {
            try
            {
                #if MAUI_PLATFORM
                return Override?.Invoke() ?? Detected.Value;
#else
                return Override?.Invoke() ?? "unknown";
#endif
            }
            catch
            {
                return "unknown";
            }
        }
    }

#if MAUI_PLATFORM
    private static readonly Lazy<string> Detected = new(ReadPlatform);

    private static string ReadPlatform()
    {
#if WINDOWS
        try
        {
            if (Environment.ProcessPath is { } path && System.Diagnostics.FileVersionInfo.GetVersionInfo(path).ProductVersion is { Length: > 0 } product)
                return product.Split('+')[0];
        }
        catch (Exception)
        {
            // Falls back to AppInfo below.
        }
#endif
        return AppInfo.Current.VersionString;
    }
#endif
}
