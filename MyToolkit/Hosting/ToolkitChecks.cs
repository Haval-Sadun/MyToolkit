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
                    problems.Add($"Colour token '{token}': '{key}' is missing from the app resources (Colors.xaml). MyToolkit controls and sheets use it; merge <tk:ToolkitColors /> in App.xaml for the defaults.");
            }
        }
    }

    public static void Styles(List<string> problems, Func<string, bool> hasStyle, IEnumerable<string> styles)
    {
        foreach (var style in styles)
        {
            if (!hasStyle(style))
                problems.Add($"Style '{style}' is missing from the app resources (Styles.xaml). MyToolkit settings rows use it; merge <tk:ToolkitStyles /> in App.xaml (after the colours) for the defaults.");
        }
    }

    /// <summary>Every theme of an <c>UseAppearance</c> list defines <c>Seed</c> (its swatch) and each required token as Light and Dark, ids are unique, and the default id exists. <c>Error</c> is left out: the set writes it itself.</summary>
    public static void ColorThemes(List<string> problems, IReadOnlyList<(string Id, IReadOnlyCollection<string> Keys)> themes, string defaultId)
    {
        if (themes.Count == 0)
        {
            problems.Add("UseAppearance: the ColorPaletteSet has no themes.");
            return;
        }

        foreach (var duplicate in themes.GroupBy(theme => theme.Id).Where(group => group.Count() > 1))
            problems.Add($"UseAppearance: two themes share the id '{duplicate.Key}'.");

        if (themes.All(theme => theme.Id != defaultId))
            problems.Add($"UseAppearance: the default theme id '{defaultId}' is not one of the themes.");

        var required = new[] { "Seed" }.Concat(RequiredColorTokens.Where(token => token != "Error").SelectMany(token => new[] { $"{token}Light", $"{token}Dark" })).ToArray();
        foreach (var (id, keys) in themes)
        {
            var missing = required.Where(key => !keys.Contains(key)).ToArray();
            if (missing.Length > 0)
                problems.Add($"UseAppearance: theme '{id}' is missing {string.Join(", ", missing)}.");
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

    /// <summary>A feature that reads strings by key needs them all in the app's resources: one message names every missing key.</summary>
    public static void StringKeys(List<string> problems, Func<string, bool> hasKey, IEnumerable<string> keys, string feature)
    {
        var missing = keys.Where(key => !hasKey(key)).ToArray();
        if (missing.Length > 0)
            problems.Add($"{feature} needs {missing.Length} string(s) missing from the app resources (AppStrings.resx): {string.Join(", ", missing)}.");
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
