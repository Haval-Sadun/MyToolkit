using MyToolkit.Services.Popups;

namespace MyToolkit.Hosting;

/// <summary>Thrown at startup with every setup problem listed, so one run shows all of them.</summary>
public sealed class MyToolkitConfigurationException(IReadOnlyList<string> problems) : Exception(Describe(problems))
{
    public IReadOnlyList<string> Problems { get; } = problems;

    private static string Describe(IReadOnlyList<string> problems)
    {
        var lines = problems.Select((problem, index) => $"  {index + 1}. {problem}");
        return $"MyToolkit is not set up correctly ({problems.Count} {(problems.Count == 1 ? "problem" : "problems")}):{Environment.NewLine}{string.Join(Environment.NewLine, lines)}";
    }
}

/// <summary>The startup checks as plain functions of delegates, so they run without MAUI and are unit-tested. The MAUI side only supplies the lookups.</summary>
public static class ToolkitChecks
{
    /// <summary>Palette tokens the toolkit controls and sheets read: each needs a <c>{Token}Light</c> and a <c>{Token}Dark</c> colour resource.</summary>
    public static readonly string[] RequiredColorTokens =
    [
        "Primary", "OnPrimary", "PrimaryContainer", "OnPrimaryContainer", "SecondaryContainer", "OnSecondaryContainer",
        "Surface", "SurfaceContainer", "SurfaceContainerHigh", "OnSurface", "OnSurfaceVariant", "Outline", "OutlineVariant", "Error",
    ];

    /// <summary>Styles the toolkit's settings rows look up by key.</summary>
    public static readonly string[] RequiredStyles = ["BodyMedium", "BodyLarge", "AppSwitchStyle"];

    public static void Options(List<string> problems, string? appName, bool hasStrings, bool hasPopups, int serviceAssemblies)
    {
        if (string.IsNullOrWhiteSpace(appName))
            problems.Add("options.AppName is not set. Call builder.UseMyToolkit(o => o.AppName = \"MyApp\").");

        if (!hasStrings)
            problems.Add("options.Strings is not set. Pass the app's ResourceManager, e.g. o.Strings = new ResourceManager(\"MyApp.Localization.AppStrings\", assembly).");

        if (!hasPopups)
            problems.Add("options.Popups is not set. Name the app's colour tokens for popups with a PopupPalette.");

        if (serviceAssemblies == 0)
            problems.Add("options.ServiceAssemblies is empty. Add the assemblies whose [Singleton]/[Transient] classes should be registered, e.g. o.ServiceAssemblies.Add(typeof(MauiProgram).Assembly).");
    }

    /// <summary>Each token needs both theme variants.</summary>
    public static void ColorTokens(List<string> problems, Func<string, bool> hasColor, IEnumerable<string> tokens)
    {
        foreach (var token in tokens)
        {
            foreach (var key in new[] { $"{token}Light", $"{token}Dark" })
            {
                if (!hasColor(key))
                    problems.Add($"Colour token '{token}': '{key}' is missing from the app resources (Colors.xaml). MyToolkit controls and sheets use it.");
            }
        }
    }

    public static void Styles(List<string> problems, Func<string, bool> hasStyle, IEnumerable<string> styles)
    {
        foreach (var style in styles)
        {
            if (!hasStyle(style))
                problems.Add($"Style '{style}' is missing from the app resources (Styles.xaml). MyToolkit settings rows use it.");
        }
    }

    /// <summary>A palette colour is a base name: a bare colour, or a Light and Dark pair.</summary>
    public static void Palette(List<string> problems, PopupPalette palette, Func<string, bool> hasColor)
    {
        void Check(string role, string? name)
        {
            if (string.IsNullOrEmpty(name))
                return;

            if (hasColor(name) || (hasColor(name + "Light") && hasColor(name + "Dark")))
                return;

            problems.Add($"PopupPalette.{role} = '{name}' does not resolve to a colour in the app resources (a bare '{name}' or '{name}Light' + '{name}Dark').");
        }

        Check(nameof(palette.Background), palette.Background);
        Check(nameof(palette.SurfaceSecondary), palette.SurfaceSecondary);
        Check(nameof(palette.SurfaceTertiary), palette.SurfaceTertiary);
        Check(nameof(palette.Border), palette.Border);
        Check(nameof(palette.Backdrop), palette.Backdrop);
        Check(nameof(palette.Text), palette.Text);
        Check(nameof(palette.TextSecondary), palette.TextSecondary);
        Check(nameof(palette.TextTertiary), palette.TextTertiary);
        Check(nameof(palette.Placeholder), palette.Placeholder);
        Check(nameof(palette.Accent), palette.Accent);
        Check(nameof(palette.AccentVariant), palette.AccentVariant);
        Check(nameof(palette.Danger), palette.Danger);
    }

    /// <summary>The toolkit registers these itself; a second registration by the app would silently replace or shadow it.</summary>
    public static void NoDuplicates(List<string> problems, IEnumerable<Type> toolkitOwned, Func<Type, int> registrations)
    {
        foreach (var type in toolkitOwned)
        {
            var count = registrations(type);
            if (count > 1)
                problems.Add($"{type.Name} is registered {count} times. MyToolkit registers it; remove the app's own registration.");
        }
    }

    /// <summary>The default error text provider reads these keys from the app's strings; each must have a text there.</summary>
    public static void ErrorTextKeys(List<string> problems, Func<string, bool> hasString, IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            if (!hasString(key))
                problems.Add($"String '{key}' is missing from options.Strings (the neutral .resx). The default error text reads it; add it, or call o.UseErrorText<T>() with the app's own provider.");
        }
    }

    public static void Required(List<string> problems, Func<Type, int> registrations, Type type, string hint)
    {
        if (registrations(type) == 0)
            problems.Add($"{type.Name} is not registered. {hint}");
    }

    public static void ThrowIfAny(List<string> problems)
    {
        if (problems.Count > 0)
            throw new MyToolkitConfigurationException(problems);
    }
}
