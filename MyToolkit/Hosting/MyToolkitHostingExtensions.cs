using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.LifecycleEvents;
using MyToolkit.Appearance;
using MyToolkit.Backup;
using MyToolkit.Controls;
using MyToolkit.Diagnostics;
using MyToolkit.Localization;
using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Services.Errors;
using MyToolkit.Services.Navigation;
using MyToolkit.Services.Net;
using MyToolkit.Services.Popups;
using MyToolkit.ViewModels;
using UXDivers.Popups.Maui;

namespace MyToolkit.Hosting;

/// <summary>The one call that sets an app up: registers the toolkit's services, fonts and handlers, and checks the app's side at startup.</summary>
public static class MyToolkitHostingExtensions
{
    private static int _used;

    // The toolkit registers these itself, so a second registration by the app is a mistake.
    private static readonly Type[] OwnedServices = [typeof(AppLogger), typeof(IErrorTextProvider), typeof(IErrorPageTheme), typeof(IErrorToastPresenter), typeof(ErrorHandler), typeof(IPopupPresenter), typeof(INetworkStatus), typeof(LogExporter), typeof(InlinePanes), typeof(SettingsSectionNavigator), typeof(BackgroundMemoryRelease)];

#if WINDOWS
    private static readonly Type[] PlatformOwned = [typeof(Platforms.Windows.MainWindowSwitcher)];
#else
    private static readonly Type[] PlatformOwned = [];
#endif

    public static MauiAppBuilder UseMyToolkit(this MauiAppBuilder builder, Action<MyToolkitOptions> configure)
    {
        var options = new MyToolkitOptions();
        configure(options);
        CheckOptions(options);
        AppIdentity.Use(options.AppName!);
        Theme.Breakpoints.Wide = options.WideFrom;
        Experiments.Load();

        if (options.Version is not null)
            AppVersionSource.Override = options.Version;

        Localizer.Initialize(options.Strings!, options.StringsVariant);

        builder.UseUXDiversPopups();
        builder.ConfigureFonts(ToolkitFonts.Register);
        var ownStart = builder.Services.Count;
        RegisterServices(builder.Services, options);
        var own = builder.Services.Skip(ownStart).ToArray();
        builder.Services.AddAnnotatedServices(options.ServiceAssemblies.ToArray());
        builder.Services.AddSingleton<IMauiInitializeService>(new StartupChecks(builder.Services, own));
        builder.Services.AddSingleton<IMauiInitializeService>(new DiagnosticsStartup(options.CrashTrail));

        if (options.HookUnhandledExceptions)
            CrashHooks.Install();

        // After the logging hooks: an unhandled exception is logged first, then marked and the trail's tail logged.
        if (options.CrashTrail)
            CrashHooks.InstallTrail();

        EditorTouch.Apply();

        if (options.FlatEntries)
            EntryChrome.Apply();

        builder.ConfigureLifecycleEvents(events => ToolkitStartup.Attach(events, options));

        // Before the platform hooks: on a trim signal the release runs first, then the memory sample and GC see its effect.
        builder.ConfigureLifecycleEvents(BackgroundMemoryRelease.Attach);
        AddPlatformHooks(builder, options);
        return builder;
    }

    private static void CheckOptions(MyToolkitOptions options)
    {
        var problems = new List<string>();
        ToolkitChecks.Options(problems, options.AppName, options.Strings is not null, options.Popups is not null, options.ServiceAssemblies.Count);
        if (Interlocked.Exchange(ref _used, 1) != 0)
            problems.Add("UseMyToolkit was called twice.");

        if (!(options.WideFrom > 0))
            problems.Add("options.WideFrom must be a width above 0.");

        if (options.Strings is not null && !StringsLoad(options.Strings))
            problems.Add("options.Strings has no resources: check the base name (namespace + file name, no .resx) and the assembly.");

        if (options.BackupServiceType is not null && options.Strings is not null)
            ToolkitChecks.StringKeys(problems, key => HasString(options.Strings, key), BackupKeys.Required, "Backup (UseBackup)");

        if (options.AppearanceConfig is { } appearance)
        {
            if (appearance.Palettes is null && appearance.Language is null)
                problems.Add("UseAppearance needs a ColorPaletteSet, a LanguageSettings, or both.");

            if (appearance.Palettes is { } palettes)
                ToolkitChecks.ColorThemes(problems, palettes.All.Select(theme => (theme.Id, (IReadOnlyCollection<string>)theme.Colors.Keys.ToArray())).ToList(), palettes.DefaultId);
        }

        ToolkitChecks.ThrowIfAny(problems);
    }

    private static bool HasString(System.Resources.ResourceManager strings, string key)
    {
        try
        {
            return strings.GetString(key, CultureInfo.InvariantCulture) is not null;
        }
        catch (System.Resources.MissingManifestResourceException)
        {
            return false;
        }
    }

    private static bool StringsLoad(System.Resources.ResourceManager strings)
    {
        try
        {
            return strings.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false) is not null;
        }
        catch (System.Resources.MissingManifestResourceException)
        {
            return false;
        }
    }

    // Registered before the app's own services: ToolkitViewModel.RunSafeAsync resolves ErrorHandler through the locator on any throw.
    private static void RegisterServices(IServiceCollection services, MyToolkitOptions options)
    {
        services.TryAddSingleton(_ => new AppLogger(options.Logging));
        services.TryAddSingleton(typeof(IErrorTextProvider), options.ErrorTextType ?? typeof(LocalizedErrorTextProvider));
        services.TryAddSingleton(typeof(IErrorPageTheme), options.ErrorPageThemeType ?? typeof(ResourceDictionaryErrorPageTheme));
        services.TryAddSingleton(typeof(IErrorToastPresenter), options.ErrorToastType ?? typeof(AppToastErrorPresenter));
        services.TryAddSingleton<ErrorHandler>();
        services.TryAddSingleton<IPopupPresenter, PopupPresenter>();
        services.TryAddSingleton<INetworkStatus, NetworkStatus>();
        services.TryAddSingleton<BackgroundMemoryRelease>();
        services.AddSingleton<IMemoryReleasable, SqlitePoolRelease>();
#if WINDOWS
        services.TryAddSingleton<Platforms.Windows.MainWindowSwitcher>();
#endif
        services.TryAddSingleton<InlinePanes>();
        services.TryAddSingleton<SettingsSectionNavigator>();
        if (options.AppearanceConfig is { } appearance)
        {
            services.TryAddSingleton(appearance);
            services.AddSingleton(typeof(SettingsSection), options.AppearanceSectionType!);
        }

        if (options.BackupServiceType is { } backup)
        {
            services.TryAddSingleton(backup);
            services.TryAddSingleton(provider => (BackupService)provider.GetRequiredService(backup));
            services.TryAddSingleton<BackupRestoreFlow>();
            services.TryAddSingleton<BeamLinkHandler>();
            services.AddSingleton(typeof(SettingsSection), options.BackupSectionType!);
            services.AddSingleton<IMauiInitializeService, BackupStartup>();
        }

        services.TryAddSingleton(provider => new LogExporter(provider.GetRequiredService<AppLogger>(), options.LogExport ?? new LogExporterOptions(options.AppName!, Array.Empty<string>(), Array.Empty<string>())));
    }

    private static void AddPlatformHooks(MauiAppBuilder builder, MyToolkitOptions options)
    {
#if ANDROID
        builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<Services.Popups.SheetSurface, Platforms.Android.SheetSurfaceHandler>());
        if (options.PopToRootOnTabReselect)
            builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<ShellItem, Platforms.Android.ToolkitShellItemHandler>());

        if (options.Android.SnackbarAnchor is { } anchor)
            Platforms.Android.AndroidSnackbar.AnchorResolver = anchor;

        builder.ConfigureLifecycleEvents(Platforms.Android.AndroidMemoryHooks.Attach);
#elif WINDOWS
        if (options.PopToRootOnTabReselect)
            builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<ShellItem, Platforms.Windows.ToolkitShellItemHandler>());

        builder.ConfigureLifecycleEvents(events => WindowsMainWindow.Attach(events, options.Windows));
#endif
    }

    /// <summary>Attaches the incoming-backup handlers once the container exists.</summary>
    private sealed class BackupStartup : IMauiInitializeService
    {
        public void Initialize(IServiceProvider provider) => _ = BackupIntake.AttachAsync(provider);
    }

    /// <summary>Runs once the container exists: what only the finished registrations can show.</summary>
    private sealed class StartupChecks(IServiceCollection services, ServiceDescriptor[] own) : IMauiInitializeService
    {
        private IServiceCollection? _services = services;

        public void Initialize(IServiceProvider provider)
        {
            var all = _services!;
            _services = null;

            var problems = new List<string>();
            int Registrations(Type type) => all.Count(descriptor => descriptor.ServiceType == type);

            // The toolkit skips a type the app registered first (TryAdd), so "none of ours present" for a type we meant to add is a duplicate too.
            int Owned(Type type)
            {
                var total = Registrations(type);
                return !own.Any(descriptor => descriptor.ServiceType == type) ? total + 1 : total;
            }

            // The default (LocalizedErrorTextProvider) is always registered, so only one that cannot be built fails here.
            int Buildable(Type type) => Builds(provider, type) ? 1 : 0;

            ToolkitChecks.NoDuplicates(problems, OwnedServices.Concat(PlatformOwned).ToArray(), Owned);
            ToolkitChecks.Required(problems, Buildable, typeof(IErrorTextProvider), "Or it could not be built: check o.UseErrorText<T>() and the dependencies of that class.");
            ToolkitChecks.ThrowIfAny(problems);
        }

        private static bool Builds(IServiceProvider provider, Type type)
        {
            try
            {
                return provider.GetService(type) is not null;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }
}
