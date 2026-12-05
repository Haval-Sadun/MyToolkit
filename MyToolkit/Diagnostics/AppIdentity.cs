using System.Text;

namespace MyToolkit.Diagnostics;

/// <summary>The app's name as <c>UseMyToolkit</c> was given it, for what the toolkit names after the app: the crash report header and the app's environment variables.</summary>
/// <remarks>Platform-free. "App" until <c>UseMyToolkit</c> runs.</remarks>
public static class AppIdentity
{
    public static string Name { get; private set; } = "App";

    /// <summary>The prefix of the app's environment variables: the name upper-cased, every other character than a letter or digit an underscore ("ZagrosTune" is ZAGROSTUNE).</summary>
    public static string EnvironmentPrefix { get; private set; } = "APP";

    /// <summary>The value of <c>{EnvironmentPrefix}_{suffix}</c>, or null when it is unset.</summary>
    public static string? EnvironmentVariable(string suffix) => Environment.GetEnvironmentVariable($"{EnvironmentPrefix}_{suffix}");

    internal static void Use(string appName)
    {
        Name = appName;
        var prefix = new StringBuilder(appName.Length);
        foreach (var c in appName)
            prefix.Append(char.IsAsciiLetterOrDigit(c) ? char.ToUpperInvariant(c) : '_');

        EnvironmentPrefix = prefix.ToString();
    }
}
