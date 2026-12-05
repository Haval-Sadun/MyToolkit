using System.Reflection;

namespace MyToolkit.Hosting;

/// <summary>The fonts MyToolkit ships (embedded in the assembly) under the aliases its sheets, popups and error page use.</summary>
public static class ToolkitFonts
{
    public const string Regular = "OpenSansRegular";
    public const string Semibold = "OpenSansSemibold";
    public const string Icons = "MaterialIcons";

    internal static void Register(Microsoft.Maui.Hosting.IFontCollection fonts)
    {
        var assembly = typeof(ToolkitFonts).Assembly;
        fonts.AddEmbeddedResourceFont(assembly, "OpenSans-Regular.ttf", Regular);
        fonts.AddEmbeddedResourceFont(assembly, "OpenSans-Semibold.ttf", Semibold);
        fonts.AddEmbeddedResourceFont(assembly, "MaterialIcons-Regular.ttf", Icons);
    }
}
