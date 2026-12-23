using System.Reflection;
using System.Resources;
using MyToolkit.Appearance;
using MyToolkit.Backup;
using MyToolkit.Localization;
using MyToolkit.Theme;
using MyToolkit.Logging;
using MyToolkit.Services.Errors;
using MyToolkit.Services.Popups;
using MyToolkit.ViewModels;

namespace MyToolkit.Hosting;

/// <summary>What an app tells <c>UseMyToolkit</c>. Required members are checked at startup; everything else has a default.</summary>
public sealed class MyToolkitOptions
{
    /// <summary>Required. Names the app in log exports and diagnostics, and its environment variables (<c>{APPNAME}_*</c>, see <see cref="Diagnostics.AppIdentity"/>).</summary>
    public string? AppName { get; set; }

    /// <summary>Required. The app's localized strings.</summary>
    public ResourceManager? Strings { get; set; }

    /// <summary>Optional second string table that takes precedence while set (a language the culture lookup cannot reach).</summary>
    public ResourceManager? StringsVariant { get; set; }

    /// <summary>Required. Which of the app's colour resources play each popup role.</summary>
    public PopupPalette? Popups { get; set; }

    /// <summary>Required, at least one. Assemblies whose [Singleton]/[Transient] classes are registered (the app, plus any library of its own that has such classes).</summary>
    public IList<Assembly> ServiceAssemblies { get; } = new List<Assembly>();

    /// <summary>Overrides the version shown in logs (the platform value can be stale).</summary>
    public Func<string?>? Version { get; set; }

    /// <summary>How much the logger keeps in memory and on disk; the defaults suit a phone app.</summary>
    public AppLoggerOptions Logging { get; set; } = new();

    /// <summary>Log export settings; defaults to the app name with no extra tags or files.</summary>
    public LogExporterOptions? LogExport { get; set; }

    /// <summary>The window width, in dip, from which every wide layout applies (<see cref="Theme.Breakpoints.Wide"/>); one view can still set its own <c>WideFrom</c>.</summary>
    public double WideFrom { get; set; } = Theme.Breakpoints.DefaultWide;

    /// <summary>Removes the native inner underline or border of an Entry (the app frames its own).</summary>
    public bool FlatEntries { get; set; } = true;

    /// <summary>A tap on the tab already showing pops it to its root (Android and Windows).</summary>
    public bool PopToRootOnTabReselect { get; set; } = true;

    /// <summary>Logs and flushes unhandled exceptions before the process goes down.</summary>
    public bool HookUnhandledExceptions { get; set; } = true;

    /// <summary>Keeps the breadcrumb trail (<c>crash-trail.log</c> in the log folder) and marks unhandled and pre-crash exceptions on it; the environment variable <c>{APPNAME}_TRAIL=0</c> turns it off.</summary>
    public bool CrashTrail { get; set; } = true;

    /// <summary>Palette tokens that must exist as {Token}Light and {Token}Dark; apps may add their own.</summary>
    public IList<string> ColorTokens { get; } = new List<string>(ToolkitChecks.RequiredColorTokens);

    /// <summary>The app's own checks, run with the toolkit's; add a message per problem.</summary>
    public Action<List<string>>? Validate { get; set; }

    public ToolkitAndroidOptions Android { get; } = new();

    public ToolkitWindowsOptions Windows { get; } = new();

    internal AppearanceOptions? AppearanceConfig { get; private set; }

    internal Type? AppearanceSectionType { get; private set; }

    internal Type? BackupServiceType { get; private set; }

    internal Type? BackupSectionType { get; private set; }

    internal Type? ErrorTextType { get; private set; }

    internal Type? ErrorToastType { get; private set; }

    internal Type? ErrorPageThemeType { get; private set; }

    /// <summary>The app's own error copy. Without it, <see cref="LocalizedErrorTextProvider"/> speaks English and uses any <c>Toolkit_Error_*</c> string the app defines in <see cref="Strings"/> instead.</summary>
    public void UseErrorText<T>() where T : class, IErrorTextProvider => ErrorTextType = typeof(T);

    /// <summary>Adds Backup and restore: the settings screen, the restore flow, beaming and link import, with the app's own <typeparamref name="T"/> (a <see cref="BackupService"/> subclass) doing what only the app knows. Needs the <c>Toolkit_Backup_*</c> strings (checked at startup, see <see cref="BackupKeys"/>).</summary>
    public void UseBackup<T>() where T : BackupService => UseBackup<T, BackupSection>();

    /// <summary>Like <see cref="UseBackup{T}"/>, with the app's own settings section (title, icon, place).</summary>
    public void UseBackup<T, TSection>() where T : BackupService where TSection : BackupSection
    {
        BackupServiceType = typeof(T);
        BackupSectionType = typeof(TSection);
    }

    /// <summary>Adds the Appearance settings screen: the colour theme (with <paramref name="palettes"/>) and the interface language (with <paramref name="language"/>), each applied on the next launch with a restart offered. Give at least one. English texts are built in; define the <c>Toolkit_Appearance_*</c> keys (<see cref="AppearanceKeys"/>) to translate or reword them.</summary>
    /// <param name="palettes">The themes, or null for no theme row; the app also calls <see cref="ColorPaletteSet.ApplyTo(ResourceDictionary)"/> from its colour dictionary.</param>
    /// <param name="language">The language setting and its list, or null for no language row.</param>
    /// <param name="restartWarningKey">Resource key of one more sentence for the theme's restart question (what a restart interrupts).</param>
    public void UseAppearance(ColorPaletteSet? palettes, LanguageSettings? language = null, string? restartWarningKey = null) => UseAppearance<AppearanceSection>(palettes, language, restartWarningKey);

    /// <summary>Like <see cref="UseAppearance(ColorPaletteSet?, LanguageSettings?, string?)"/>, with the app's own settings section (title, icon, place).</summary>
    public void UseAppearance<TSection>(ColorPaletteSet? palettes, LanguageSettings? language = null, string? restartWarningKey = null) where TSection : AppearanceSection
    {
        AppearanceConfig = new AppearanceOptions(palettes, language, restartWarningKey);
        AppearanceSectionType = typeof(TSection);
        Localizer.AddDefaults(AppearanceKeys.English);
    }

    /// <summary>Replaces the default toast (swipe-dismissable, with a Details action).</summary>
    public void UseErrorToast<T>() where T : class, IErrorToastPresenter => ErrorToastType = typeof(T);

    /// <summary>Replaces the default error page colours (resource dictionary keys).</summary>
    public void UseErrorPageTheme<T>() where T : class, IErrorPageTheme => ErrorPageThemeType = typeof(T);
}

public sealed class ToolkitAndroidOptions
{
#if ANDROID
    /// <summary>The native view a toast sits above (a mini player), or null for none.</summary>
    public Func<Page, global::Android.Views.View?>? SnackbarAnchor { get; set; }
#endif
}

public sealed class ToolkitWindowsOptions
{
#if WINDOWS
    /// <summary>Menu ids the toolkit handles itself: put them in <see cref="Menu"/> for "show the window" and "quit".</summary>
    public const uint ShowCommand = uint.MaxValue - 1;

    public const uint QuitCommand = uint.MaxValue - 2;

    /// <summary>The main window's first size in device-independent units, used until a saved size exists.</summary>
    public (double Width, double Height) DefaultSize { get; set; } = (1200, 800);

    /// <summary>Called once with the main window when it is created, for what only the app knows (taskbar buttons, shortcuts). Unsubscribe from <c>window.Closed</c>.</summary>
    public Action<Microsoft.UI.Xaml.Window>? OnMainWindowCreated { get; set; }

    /// <summary>Set to give the app a notification-area icon; the main window's close button then hides it while <see cref="TrayOptions.HideOnClose"/> says so.</summary>
    public TrayOptions? Tray { get; set; }
#endif
}

#if WINDOWS
/// <summary>The notification-area icon: its menu (built when the window is created, so localized text works), what a click does, and when closing the window only hides it.</summary>
public sealed class TrayOptions
{
    public string Tip { get; set; } = "";

    /// <summary>Include <see cref="ToolkitWindowsOptions.ShowCommand"/> and <see cref="ToolkitWindowsOptions.QuitCommand"/> for the toolkit's own entries.</summary>
    public Func<IReadOnlyList<MyToolkit.Platforms.Windows.TrayMenuItem>> Menu { get; set; } = () => [];

    /// <summary>The id of any other menu entry that was picked.</summary>
    public Action<uint>? OnCommand { get; set; }

    /// <summary>A single left click; a double click always shows the main window.</summary>
    public Action? OnClick { get; set; }

    /// <summary>True while closing the window should only hide it (music playing, say); otherwise it closes.</summary>
    public Func<bool> HideOnClose { get; set; } = () => false;
}
#endif
