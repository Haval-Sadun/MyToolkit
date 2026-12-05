using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.LifecycleEvents;
using MyToolkit.Localization;
using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Services.Errors;
using MyToolkit.Services.Net;
using MyToolkit.Services.Popups;
using UXDivers.Popups.Maui;

namespace MyToolkit.Hosting;

/// <summary>The one call that sets an app up: registers the toolkit's services, fonts and handlers, and checks the app's side at startup.</summary>
public static class MyToolkitHostingExtensions
{
    private static int _used;

    // The toolkit registers these itself, so a second registration by the app is a mistake.
    private static readonly Type[] OwnedServices = [typeof(AppLogger), typeof(IErrorTextProvider), typeof(IErrorPageTheme), typeof(IErrorToastPresenter), typeof(ErrorHandler), typeof(IPopupPresenter), typeof(INetworkStatus), typeof(LogExporter)];

    public static MauiAppBuilder UseMyToolkit(this MauiAppBuilder builder, Action<MyToolkitOptions> configure)
    {
        var options = new MyToolkitOptions();
        configure(options);
        CheckOptions(options);

        if (options.Version is not null)
            AppVersionSource.Override = options.Version;

        Localizer.Initialize(options.Strings!, options.StringsVariant);

        builder.UseUXDiversPopups();
        builder.ConfigureFonts(ToolkitFonts.Register);
        var ownStart = builder.Services.Count;
        RegisterServices(builder.Services, options);
        var own = builder.Services.Skip(ownStart).ToArray();
        builder.Services.AddAnnotatedServices(options.ServiceAssemblies.ToArray());
        builder.Services.AddSingleton<IMauiInitializeService>(new StartupChecks(builder.Services, own, options.ErrorTextType is not null));

        if (options.HookUnhandledExceptions)
            CrashHooks.Install();

        if (options.FlatEntries)
            EntryChrome.Apply();

        AddPlatformHooks(builder, options);
        builder.ConfigureLifecycleEvents(events => ToolkitStartup.Attach(events, options));
        return builder;
    }

    private static void CheckOptions(MyToolkitOptions options)
    {
        var problems = new List<string>();
        ToolkitChecks.Options(problems, options.AppName, options.Strings is not null, options.Popups is not null, options.ServiceAssemblies.Count);
        if (Interlocked.Exchange(ref _used, 1) != 0)
            problems.Add("UseMyToolkit was called twice.");

        if (options.Strings is not null && !StringsLoad(options.Strings))
            problems.Add("options.Strings has no resources: check the base name (namespace + file name, no .resx) and the assembly.");

        ToolkitChecks.ThrowIfAny(problems);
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
        services.TryAddSingleton<AppLogger>();
        if (options.ErrorTextType is { } text)
            services.TryAddSingleton(typeof(IErrorTextProvider), text);

        services.TryAddSingleton(typeof(IErrorPageTheme), options.ErrorPageThemeType ?? typeof(ResourceDictionaryErrorPageTheme));
        services.TryAddSingleton(typeof(IErrorToastPresenter), options.ErrorToastType ?? typeof(AppToastErrorPresenter));
        services.TryAddSingleton<ErrorHandler>();
        services.TryAddSingleton<IPopupPresenter, PopupPresenter>();
        services.TryAddSingleton<INetworkStatus, NetworkStatus>();
        services.TryAddSingleton(provider => new LogExporter(provider.GetRequiredService<AppLogger>(), options.LogExport ?? new LogExporterOptions(options.AppName!, Array.Empty<string>(), Array.Empty<string>())));
    }

    private static void AddPlatformHooks(MauiAppBuilder builder, MyToolkitOptions options)
    {
#if ANDROID
        if (options.PopToRootOnTabReselect)
            builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<ShellItem, Platforms.Android.ToolkitShellItemHandler>());

        if (options.Android.SnackbarAnchor is { } anchor)
            Platforms.Android.AndroidSnackbar.AnchorResolver = anchor;
#endif
    }

    /// <summary>Runs once the container exists: what only the finished registrations can show.</summary>
    private sealed class StartupChecks(IServiceCollection services, ServiceDescriptor[] own, bool errorTextSet) : IMauiInitializeService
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
                var intended = type != typeof(IErrorTextProvider) || errorTextSet;
                return intended && !own.Any(descriptor => descriptor.ServiceType == type) ? total + 1 : total;
            }

            ToolkitChecks.NoDuplicates(problems, OwnedServices, Owned);
            ToolkitChecks.Required(problems, Registrations, typeof(IErrorTextProvider), "Call o.UseErrorText<T>() with the app's localized error text.");
            ToolkitChecks.ThrowIfAny(problems);
        }
    }
}
