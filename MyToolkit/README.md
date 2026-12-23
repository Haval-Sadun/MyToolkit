# MyToolkit

An opinionated .NET MAUI base layer for new apps. You reference it, make one call (`builder.UseMyToolkit(...)`) and get navigation, popups, controls, error handling, logging, theme, localization, storage and crash diagnostics. It is **not** a menu of optional helpers: the app follows its conventions, and a startup check tells you in one message everything that is not set up correctly.

Targets: `net11.0-android`, `net11.0-ios`, `net11.0-windows10.0.19041.0`, plus a platform-free `net11.0` (no MAUI; for a Core project and unit tests). License: MIT; the bundled fonts are Apache 2.0 (`THIRD-PARTY-NOTICES.txt`).

## Contents

1. [Start a new app in 10 minutes](#start-a-new-app-in-10-minutes)
2. [What UseMyToolkit does](#what-usemytoolkit-does)
3. [Options reference](#options-reference)
4. [What the startup check verifies](#what-the-startup-check-verifies)
5. [Conventions the app follows](#conventions-the-app-follows)
6. [What you get, by area](#what-you-get-by-area)
7. [Appearance: colour theme and language](#appearance-colour-theme-and-language)
8. [Swipes and drags](#swipes-and-drags)
9. [Networking](#networking)
10. [Images and the Windows tray icon](#images-and-the-windows-tray-icon)
11. [Platform notes](#platform-notes)
12. [Where to put things](#where-to-put-things)
13. [Troubleshooting](#troubleshooting)

## Start a new app in 10 minutes

Created from `dotnet new maui`. The steps were run against a throwaway blank app (Windows run, Android build) that referenced the source project; `GlobalUsings.cs` was not part of that run.

### 1. Project file

Reference MyToolkit and pin the same MAUI version it uses (a lower `Microsoft.Maui.Controls` fails restore with NU1605):

```xml
<ItemGroup>
    <PackageReference Include="Microsoft.Maui.Controls" Version="11.0.20" />
    <PackageReference Include="Haval.MyToolkit" Version="2.1.4" />
    <!-- or, while developing against the source: -->
    <!-- <ProjectReference Include="..\..\Shared\MyToolkit\MyToolkit.csproj" /> -->
</ItemGroup>
```

Windows apps stay unpackaged (`<WindowsPackageType>None</WindowsPackageType>`, the template default). Keep the app's `nuget.config` free of unreachable sources.

### 2. Strings

Add a neutral resource file, for example `Localization/AppStrings.resx` (any keys; the toolkit's own texts have English defaults). One `.resx` per extra language beside it (`AppStrings.ku.resx`, ...).

### 3. MauiProgram

```csharp
using MyToolkit.Hosting;
using MyToolkit.Services.Popups;

public static MauiApp CreateMauiApp()
{
    var builder = MauiApp.CreateBuilder();
    builder.UseMauiApp<App>();
    builder.UseMyToolkit(options =>
    {
        options.AppName = "MyApp";
        options.Strings = new ResourceManager("MyApp.Localization.AppStrings", typeof(MauiProgram).Assembly);
        options.ServiceAssemblies.Add(typeof(MauiProgram).Assembly);
        options.Popups = new PopupPalette { Background = "SurfaceContainer", Text = "OnSurface", Accent = "Primary" };
    });
    return builder.Build();
}
```

Four options are required: `AppName`, `Strings`, `ServiceAssemblies` (at least one), `Popups`. Everything else has a default.

### 4. App.xaml: default theme

```xml
<Application xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:tk="http://schemas.haval.dev/mytoolkit"
             x:Class="MyApp.App">
    <Application.Resources>
        <ResourceDictionary>
            <ResourceDictionary.MergedDictionaries>
                <tk:ToolkitColors />
                <!-- your own colour dictionary here replaces any key -->
                <tk:ToolkitStyles />
            </ResourceDictionary.MergedDictionaries>
        </ResourceDictionary>
    </Application.Resources>
</Application>
```

`ToolkitColors` is a Material 3 role palette (`{Token}Light` / `{Token}Dark`, 14 tokens); `ToolkitStyles` has the styles the controls look up by key (`BodyLarge`, `BodyMedium`, `AppSwitchStyle`). Replace the colours by merging your own dictionary with the same keys **between** the two: the styles resolve colours when they load. Every XAML namespace of the toolkit is one URI, `http://schemas.haval.dev/mytoolkit` (prefix `tk` by convention), never `clr-namespace:MyToolkit...`.

### 5. Android: MainActivity

```csharp
public class MainActivity : MyToolkit.Platforms.Android.ToolkitActivity
{
}
```

Keep the template's `[Activity(...)]` attribute. `ToolkitActivity` carries the segmented-control swipe routing, the tab-bar inset fix, activity-result plumbing (`IntentSenderLauncher`) and edge handling; the startup check fails if `MainActivity` derives from anything else.

### 6. Global usings (optional but recommended)

The toolkit follows the house rule of files without `using` ceremony. Put this in the app's `GlobalUsings.cs`:

```csharp
global using MyToolkit.Collections;
global using MyToolkit.Controls;
global using MyToolkit.Controls.Sheets;
global using MyToolkit.Diagnostics;
global using MyToolkit.Gestures;
global using MyToolkit.Localization;
global using MyToolkit.Logging;
global using MyToolkit.Services;
global using MyToolkit.Services.Concurrency;
global using MyToolkit.Services.Errors;
global using MyToolkit.Services.Navigation;
global using MyToolkit.Services.Net;
global using MyToolkit.Services.Popups;
global using MyToolkit.Services.Toasts;
global using MyToolkit.Storage;
global using MyToolkit.Text;
global using MyToolkit.Theme;
global using MyToolkit.Threading;
global using MyToolkit.ViewModels;
global using MyToolkit.Views;
```

Add `MyToolkit.Hosting` only where `UseMyToolkit` is called.

### 7. Run it

The first run validates the setup. A complete app starts; an incomplete one stops with one message listing every problem (see below). Logs are written to `{AppData}/logs/` (`app.log`, `errors.log`, `crash-trail.log`).

## What UseMyToolkit does

One call, in this order:

- Checks the options (the first problems are thrown before anything is registered).
- Registers the UXDivers popup host, the embedded fonts (OpenSans Regular and Semibold as `OpenSansRegular` / `OpenSansSemibold`, Material Icons as `MaterialIcons`; constants in `ToolkitFonts`; popups and controls always use them, an app cannot swap them) and initializes `Localizer` with `Strings` (and `StringsVariant`).
- Registers, with `TryAdd` and the error pipeline first: `AppLogger`, `IErrorTextProvider`, `IErrorPageTheme`, `IErrorToastPresenter`, `ErrorHandler`, `IPopupPresenter`, `INetworkStatus`, `LogExporter`, `BackgroundMemoryRelease`, `InlinePanes`, `SettingsSectionNavigator` (Windows also `MainWindowSwitcher`).
- Scans `ServiceAssemblies` for classes marked `[Singleton]` / `[Transient]` (optionally `(typeof(IService))`) and registers them. Never write registration lines for plain classes.
- Installs the crash net (unhandled exceptions logged and flushed; the breadcrumb trail), the flat Entry look, the Android tab re-tap handler, and the lifecycle hooks (startup stage 2, background memory release).

## Options reference

| Option | Default | Meaning |
|---|---|---|
| `AppName` | required | Names the app in log exports and diagnostics, and builds its environment variables: `{APPNAME}_EXPERIMENT`, `{APPNAME}_TRAIL` (upper-case, non-alphanumerics become `_`) |
| `Strings` | required | The app's `ResourceManager`; `{loc:Localize Key}` and `Localizer.Get(key)` read it |
| `StringsVariant` | none | A second table that wins while set (a language the culture lookup cannot reach, e.g. Sorani) |
| `Popups` | required | `PopupPalette`: which of the app's colour resources play each popup role (names resolve bare or as a `{Name}Light` / `{Name}Dark` pair) |
| `ServiceAssemblies` | required (one) | Assemblies scanned for `[Singleton]` / `[Transient]` |
| `Version` | platform value | Version shown in logs (the platform value can be stale on Windows) |
| `LogExport` | app name only | `LogExporterOptions`: extra event tags and files for the log export, and `MaxRollingBytes` (2 MB of rolling logs) |
| `WideFrom` | `900` | Window width (dip) from which wide layouts apply, app-wide (`Breakpoints.Wide`); one view can still set its own `WideFrom` |
| `FlatEntries` | `true` | Removes the native Entry underline/border |
| `PopToRootOnTabReselect` | `true` | Android: tapping the tab already showing pops it to its root |
| `HookUnhandledExceptions` | `true` | Logs and flushes unhandled exceptions |
| `CrashTrail` | `true` | Breadcrumb file `crash-trail.log`; `{APPNAME}_TRAIL=0` turns it off |
| `ColorTokens` | the 14 required | Tokens that must exist as `{Token}Light` / `{Token}Dark`; add your own to have them checked too |
| `Validate` | none | Your own checks: add a message per problem to the list |
| `UseAppearance(palettes, language, restartWarningKey)` | off | The Appearance settings screen (theme row, language row, or both), see [Appearance](#appearance-colour-theme-and-language) |
| `UseBackup<T>()` | off | Backup and restore, see [Backup and restore](#backup-and-restore) |
| `UseErrorText<T>()` | `LocalizedErrorTextProvider` | Your own error wording (`IErrorTextProvider`) |
| `UseErrorToast<T>()` | `AppToastErrorPresenter` | Replaces the toast |
| `UseErrorPageTheme<T>()` | `ResourceDictionaryErrorPageTheme` | Replaces the error page colours |
| `Android.SnackbarAnchor` | none | The native view a toast sits above (a mini player) |

## What the startup check verifies

Two stages; each throws one `MyToolkitConfigurationException` that lists every problem it found, numbered, so one run shows everything.

1. **While building** (`UseMyToolkit` and `Build()`): required options present, `Strings` loads, called once, no toolkit-owned service registered twice by the app (including an app registration made before `UseMyToolkit`), an `IErrorTextProvider` can be built.
2. **On the first platform window** (Android `OnCreate` of a MAUI activity, Windows `OnWindowCreated`, iOS the first of `FinishedLaunching` / `SceneWillConnect` / `OnActivated`): every colour token exists as `{Token}Light` and `{Token}Dark`, the required styles exist, every `PopupPalette` name resolves, and on Android `MainActivity` derives from `ToolkitActivity`. Then it applies the popup theme. Your own `Validate` runs here too.

The pure part is `ToolkitChecks` (platform-free, unit-tested); the default `ToolkitColors` / `ToolkitStyles` are guarded by a test that they define everything it requires.

## Conventions the app follows

- **MVVM:** view-models derive `ToolkitViewModel` (`RunSafeAsync`, `IsBusy`, error routing to `ErrorHandler`); pages derive `ToolkitPage`, which wires the navigation lifecycle (`ILifecycleAware`), safe areas and keyboard insets. Transient detail pages dispose their view-model when popped; tab roots set `DisposeViewModelOnPop = false`.
- **Navigation:** `Navigator` for Shell navigation (never `Shell.Current.GoToAsync`); `TransientPageNavigation` for transient drill-down pages (call `TransientPageNavigation.ReleasePopped` from `Shell.OnNavigated`); `MainShell.Current` instead of `Shell.Current` where a second window can exist.
- **Dialogs:** `IPopupPresenter` for every dialog, toast, sheet and form; no manual UXDivers wiring.
- **Errors:** throw `AppException` for a failure with a user-facing message; anything else reaches `ErrorHandler` (logged in full, toast with Details, report page).
- **Logging:** `AppLogger` (size-rotated `app.log`, persistent `errors.log`), tuned per app with `options.Logging = new AppLoggerOptions { MemoryLines = 500, FileCount = 3 }`; `LogDetailEvent` for routine lines kept in memory until a problem saves them; `LogEvent("area.name", ("key", value))` for structured lines; `SilentFailure.Log` for best-effort work; never log full URLs, cookies or tokens.
- **Registration:** `[Singleton]` / `[Transient]` on the class; `ServiceAssemblies` finds it.
- **Colours:** controls read `ThemeColors.Set(target, property, "Token")` which binds `{Token}Light` / `{Token}Dark`; the app supplies the tokens (or uses `ToolkitColors`).
- **Wide layouts:** `Breakpoints.Wide` (900 dip unless `options.WideFrom` says otherwise, by width, not orientation); `AdaptiveMasterDetailView` + `InlinePanes` for master-detail; anything that should hide while a detail pane is inline sets `InlinePanes.HideWhenInlined`.
- **Settings screens:** a `SettingsSection` subclass per screen, hub and navigator from the toolkit.
- **Memory:** every event subscription needs its unsubscription; types that can release memory when the app is backgrounded implement `IMemoryReleasable` and register as such.
- **UI is XAML** with `x:DataType`; code-behind only for view plumbing.

## What you get, by area

| Area | Types |
|---|---|
| MVVM and pages | `ToolkitViewModel`, `ToolkitPage`, `ILifecycleAware`, `ErrorReportPage` |
| Navigation | `Navigator`, `TransientPageNavigation`, `MainShell`, `AdaptiveMasterDetailView`, `InlinePanes`, `PaneNavigator<TKey>`, `PaneSelection<TKey>`, `PaneScope`, `IInlineHostable` |
| Popups and toasts | `IPopupPresenter`, `PopupTheme`, `PopupPalette`, `AppToast`, bottom sheets (`ChooseAsync`, `ToggleAsync`, `PickActionAsync`, `RunActionAsync`) |
| Controls | `IconButton`, `PillButton`, `FilterChip`, `SegmentedControl`, `SettingsRow`, `SettingsScaffold`, `DetailHeader`, `DetailTopBar`, `EmptyStateView`, `BarChartView`, `ProgressRing`, `PercentBar`, `SkeletonView`, `LazyView`, `FitRowLayout`, `FixedCellGridView`, `EdgeFade` |
| Gestures | `DragArea` (every swipe and drag, see Swipes and drags), `DragRules` (its numbers, `DragGesture` and the velocity tracker), `PropertyChangeWait` |
| Networking | `ResilientHttp.Create()` (an `HttpClient` with gzip, Happy Eyeballs connect, HTTP/3 or TCP by one setting with no fallback, one retry on a stale pooled connection), `ResilientHttpOptions`, `ResilientHttpHandler`, `INetworkStatus`. One client per concern (metadata, streaming, downloads). Pass `QuicTransport` where .NET has no QUIC (Android: the toolkit's `Platforms/Android/CronetHttpHandler`). |
| Networking extras | `LoopbackServer` (a loopback HTTP server on a free port), `HttpByteRange` (token path, `Range` parsing, 206 headers, ranged copy) |
| Device transfer | `BeamProtocol` (tag, link scheme, port, code length), `BeamSender`, `BeamReceiver`, `BeamLink`: a file between two devices on one network, unlocked by a code (AES-GCM, PBKDF2); an app only receives beams of its own tag |
| QR | `QrImage.Png(text)`, `IQrScanner` / `NoQrScanner` (the scanner itself stays in the app: camera code needs platform packages) |
| Updates | `UpdateService` (GitHub releases, resumable download, install), `GithubReleaseChecker`, `ResumableDownloader`, `AppUpdate` |
| Bubbles and marks | `Bubble` (a `BubbleView` with a tail shown over any control: `Bubble.Toggle(anchor)`, template via `Bubble.Template`; `Bubble.Width`/`Bubble.Height` are optional and fit the content when unset), `MarkTrack` (marks on a slider-like track), `ShareToStarConverter` |
| Disk cache | `DiskFileCache` (size-capped LRU file cache with retained entries and a writer for partial downloads). One writer per key; other readers can serve the partial (`OpenPartial`) and follow a live writer (`WriterOf`, then `DiskCacheWriter.WaitForMoreAsync` until `Ended`) instead of downloading again |
| Text catalogs | `EnglishTextCatalog` (English message to resource key), `LogAreaFilter` (diagnostics area chips) |
| Settings hub | `SettingsSection`, `SettingsHubViewModel`, `SettingsHubPage`, `SettingsSectionPage`, `SettingsSectionNavigator` |
| Theme | `ToolkitColors`, `ToolkitStyles`, `ThemeColors`, `Motion`, `Breakpoints`, `AdaptiveGrid`, `Direction` |
| Localization | `Localizer`, `{loc:Localize}`, `LanguageCatalog`, `LanguageSettings` |
| Errors | `AppException`, `ErrorHandler`, `IErrorTextProvider` / `LocalizedErrorTextProvider`, `IErrorToastPresenter`, `IErrorPageTheme` |
| Logging and diagnostics | `AppLogger`, `LogExporter`, `LogEvents`, `SilentFailure`, `Perf`, `CrashTrail`, `CrashReport`, `MiniDumpReader`, `AppExitReporter`, memory monitors, `Experiments`, `UiWatchdog` |
| Storage | `ITextStorage`, `ISheetPreferences`, `IPreferenceStore`, `SqliteBackup`, `SqliteSchemaUpgrader`, `ImageDiskCache`, `CachedImageConverter` |
| Concurrency and collections | `OrderedTaskQueue`, `SingleFlight<T>`, `CancellableLoad`, `BackgroundTaskTracker`, `BulkObservableCollection<T>`, `WeakList<T>`, `BatchedFill`, LRU types |
| Platform | `ToolkitActivity`, `IntentSenderLauncher` (Android); `AppTitleBar`, `WindowPlacement`, `MainWindowSwitcher` (Windows) |

The platform-free subset (the files listed in `PlatformFree.props`) compiles for plain `net11.0`, so a Core project can use `AppLogger`, `Localizer`, the storage and concurrency types, and test them without MAUI.

## Backup and restore

One opt-in feature: back up the app's SQLite database and settings to a zip, restore it (add to the data or replace it), send it over Wi-Fi, share it, or import it from a link or another app.

1. Inherit `BackupService` and override what only the app knows: `DatabasePath`, `BeamProtocol` (tag and link scheme; keep them once shipped; its `MaxBytes`, 256 MB, is the largest backup taken over Wi-Fi or from a link), `PreferenceKeys`, `CurrentSchemaVersion`, `OpenConnection`, `Upgrade`, `IsBusy`, `ClearPools`. Override `CanMerge` and `MergeAsync` to offer "add to my data" (it returns rows for the report); without them only Replace is offered.
2. `o.UseBackup<MyBackup>()` in `UseMyToolkit` registers the service, the flow and the settings section. Add the `Toolkit_Backup_*` strings (`BackupKeys.Required`) to the app resources: a missing one fails at startup with the list.
3. At launch, before the database opens: `services.GetRequiredService<BackupService>().ApplyCommittedRestore()`.
4. Android: put `[IntentFilter]`s for zip files and the beam scheme on `MainActivity` (the manifest comes from the app's own class) and call `IncomingBackupReader.Handle(this, intent, scheme)` in `OnCreate` (fresh start only) and `OnNewIntent`.

Example (a notes app with its own EF Core / SQLite database):

```csharp
public sealed class NotesBackupService(AppLogger logger, IDbContextFactory<NotesDbContext> database) : BackupService(logger)
{
    public static string DatabaseFile => Path.Combine(FileSystem.AppDataDirectory, "notes.sqlite3");

    public override string DatabasePath => DatabaseFile;

    // Tag and scheme are the wire format: never change them after release.
    public override BeamProtocol BeamProtocol { get; } = new("NTB", "notesbeam");

    protected override IReadOnlyList<PreferenceKey> PreferenceKeys { get; } = [new("theme", PreferenceKind.Text), new("font.size", PreferenceKind.Int)];

    protected override int CurrentSchemaVersion => NotesSchema.CurrentVersion;

    protected override DbConnection OpenConnection(string path, bool readOnly) => new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite, Pooling = false }.ToString());

    protected override void Upgrade(DbConnection connection) => NotesSchema.Upgrade((SqliteConnection)connection);

    protected override bool IsBusy(DbException exception) => exception is SqliteException { SqliteErrorCode: 5 or 6 };

    protected override void ClearPools() => SqliteConnection.ClearAllPools();

    // Optional: without these two, only Replace is offered.
    public override bool CanMerge => true;

    protected override async Task<BackupMergeResult> MergeAsync(string preparedPath, CancellationToken cancellationToken)
    {
        var added = await NotesMerger.MergeAsync(database, preparedPath, cancellationToken);
        return new([new("", "Report_Notes", added.Notes), new("", "Report_Tags", added.Tags)]);
    }
}
```

```csharp
// MauiProgram
builder.UseMyToolkit(options =>
{
    // ...
    options.UseBackup<NotesBackupService>();
});
builder.Services.AddDbContextFactory<NotesDbContext>(o => o.UseSqlite($"Data Source={NotesBackupService.DatabaseFile}"));

// First thing at launch, before the database is opened
services.GetRequiredService<BackupService>().ApplyCommittedRestore();

// Android MainActivity
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataMimeTypes = ["application/zip", "application/x-zip-compressed"])]
[IntentFilter([Intent.ActionSend], Categories = [Intent.CategoryDefault], DataMimeTypes = ["application/zip", "application/x-zip-compressed"])]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "notesbeam")]
public class MainActivity : ToolkitActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (savedInstanceState is null)
            IncomingBackupReader.Handle(this, Intent, "notesbeam");
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        IncomingBackupReader.Handle(this, intent, "notesbeam");
    }
}
```

The report row is `(icon glyph, the app's resource key for the label, count)`; rows with a count of 0 are hidden.

## Appearance: colour theme and language

`o.UseAppearance(...)` adds a settings screen with a colour-theme row (a palette sheet with round swatches and a preview) when you pass a `ColorPaletteSet`, and a language row when you pass a `LanguageSettings`; give one or both. Both apply on the next launch, and a restart is offered right away. Your app defines the palettes; the toolkit does the choosing, saving and applying.

```csharp
// Theme/AppPalettes.cs: every palette defines {Token}Light / {Token}Dark pairs plus "Seed" (the swatch colour)
public static class AppPalettes
{
    public static readonly ColorPalette Sun = new("sun", "Sun", "Warm gold on near-black", new Dictionary<string, string>
    {
        ["Seed"] = "#F2A900",
        ["PrimaryLight"] = "#7A5900", ["PrimaryDark"] = "#FFC93C",
        // ... the rest of ColorPaletteSet.RequiredKeys and your own tokens
    });
    public static readonly ColorPalette Teal = new("teal", "Teal", "Cool and calm", new Dictionary<string, string> { /* ... */ });

    // preference key, the themes, the default id, and an optional hook for colours of your own that derive from a theme
    public static ColorPaletteSet Set { get; } = new("color_palette", [Sun, Teal], "sun", (resources, palette) =>
        resources["CardMutedLight"] = Color.FromArgb(palette.Colors["OnSurfaceLight"]).WithAlpha(0.72f));
}

// Resources/Styles/Colors.xaml.cs: the dictionary App.xaml merges first
public partial class AppColors : ResourceDictionary
{
    public AppColors()
    {
        InitializeComponent();
        AppPalettes.Set.ApplyTo(this);
    }
}

// Languages (platform-free): the picker shows NativeName; DetailKey and Badge are optional
public static readonly LanguageSettings Language = new("app.language", new LanguageCatalog(
[
    new(LanguageCatalog.System, null),
    new("en", "English", DetailKey: "Language_DetailEnglish"),
    new("ckb", "کوردی (سۆرانی)", IsRightToLeft: true, Badge: "ک"),
]));

// MauiProgram: call Language.ApplyAtStartup() first thing, before any page reads its text
builder.UseMyToolkit(options =>
{
    // ...
    options.UseAppearance(AppPalettes.Set, Language, restartWarningKey: "Restart_PlaybackStops");   // pass null for either set; the warning is optional
    // options.UseAppearance<MyAppearanceSection>(AppPalettes.Set, Language);                        // your own section: another title, icon or order
});
```

The startup check lists a theme that lacks `Seed` or a required token (as `{Token}Light` and `{Token}Dark`, the same tokens as `ColorTokens` without `Error`), duplicate theme ids, and a default id that is not one of the themes, so a bad palette fails with a message instead of a crash. A section of your own derives from `AppearanceSection` and overrides `TitleKey`, `Glyph` or `Order`.

The screen works at once in English: the toolkit registers English defaults for every `Toolkit_Appearance_*` key (`AppearanceKeys.English`). To translate or reword it, add the keys (`AppearanceKeys.Required`) to the app resources; the app's text always wins. `ThemeNextTime` takes the theme name and the app name (`{0}`, `{1}`), `ThemeRestart` the same, `LanguageHint` and `LanguageRestartMessage` the app name (`{0}`). `restartWarningKey` names one more string appended to the theme's restart question (what a restart interrupts, such as playback); leave it out for none.

## Swipes and drags

Every swipe and drag in an app is one control, `tk:DragArea`: it owns the pan on its `Source` view and does whichever of skip, dismiss and reveal you set up. The page binds properties and handles events; there is no pan handler in its code-behind, and nothing else adds a `PanGestureRecognizer`.

```xml
<Grid x:Name="Card">                                            <!-- the view the pan sits on -->
    <Border tk:DragArea.Follows="True" />                       <!-- views that follow a sideways drag -->

    <tk:DragArea Margin="16,0" Source="{x:Reference Card}"
                 NextCommand="{Binding NextCommand}" PreviousCommand="{Binding PreviousCommand}"
                 CanSwipeNext="{Binding CanNext}" CanSwipePrevious="{Binding CanPrevious}" ContentKey="{Binding CurrentKey}"
                 NextGlyph="{x:Static theme:Icons.SkipNext}" PreviousGlyph="{x:Static theme:Icons.SkipPrevious}" />
</Grid>
```

| Feature | Set up | What a drag does |
|---|---|---|
| Skip (sideways) | `NextCommand`, `PreviousCommand`, `CanSwipeNext/Previous`, `ContentKey`, glyphs, `Follows` views; `IsSkipEnabled` turns it off | The marked views follow and fade, a glyph shows at the edge they leave, a tick marks the point of no return; a commit slides them out, runs the command, waits for `ContentKey` (or 700 ms) and slides the new content in. Left is next. |
| Dismiss | `DismissInstead`, `DismissTarget`, `DismissDirections` (default both ways sideways; a sheet: `Down`), `DismissCommand`; `FollowRatio="1"`, `DragFade="0"` for a sheet that sticks to the finger | The target follows and, far or fast enough, slides off and the command runs. Put the area on the sheet's handle (`AxisLockDistance="1"` starts it at once). |
| Reveal | `CanReveal`, `RevealDirection`, `RevealHost`, `RevealSurface`, `RevealExtent`, `RevealCommand`, `RevealShare` | A hidden view is dragged in (a bottom sheet pulled up, a panel from the edge) and, far or fast enough, `RevealCommand` runs and it rises into place. Without a surface the page moves things itself from `DragChanged`. While `IsRevealActive`, the page's own show animation must not run. |
| Anything else | `VerticalMoved`, `VerticalReleased` | A vertical drag no feature claimed goes to the page with `X`, `Y`, the speed and `Cancelled`; the control moves nothing. `PlayerPage` moves its root with them. |

| Event | When |
|---|---|
| `Starting` | A pan begins; set `e.Cancel` to ignore the gesture. |
| `Started`, `AxisLocked` | An accepted gesture begins; its direction was decided. |
| `DragStarted`, `DragChanged`, `DragCommitted`, `DragSettled`, `DragEnded` | A dismiss or reveal drag (`Kind`): it counts, moves, commits (a dismiss has slid out, a reveal is about to rise, a skip is about to start), sprang back, ended. |
| `Finished` | A gesture settled: `Outcome` (`Next`, `Previous`, `Cancelled`, `NoMore`, `Dismissed`, `Revealed`, `Ignored`), `X`, `Y`. |

Methods: `Reset()` puts everything back at once (call it when the screen opens); `InterruptReveal()` for a page that takes the reveal's views over; `TickWhenCrossed(bool)` and `ResetTick()` share the haptic with a drag the page handles itself; static `RestAsync`, `HoldLayer`, `ReleaseLayer` for a page that moves its own big view.

Notes:
- The numbers are `DragRules` (platform-free, one record): axis lock 12 dip, flick 600 dip/s, follow 0.6, commit 22% of the extent, at least 80 dip. The area exposes them as properties (`AxisLockDistance`, `CommitShare`, `MinimumCommitDistance`, `FlickVelocity`, `MinimumFlickDistance`, `FollowRatio`, `RevealShare`, `RevealMinimumDistance`); set them in the XAML, they are read when the first drag starts.
- `DragRules`, `DragGesture` (the state of one drag) and `PanVelocityTracker` are in `Gestures/DragRules.cs` and run in the unit tests; `PropertyChangeWait` waits for a property with a timeout.
- References: `MiniPlayerView` (skip, dismiss when idle, reveal under the finger), `PlayerPage` (skip, the vertical drag, the queue as a reveal, two dismiss handles) and `SheetPopup` (a dismiss handle); tests in `DragGestureTests`, `DragRulesTests`, `DragCommitRulesTests`, `DragRevealMathTests` and `PropertyChangeWaitTests`.

## Networking

`ResilientHttp.Create()` returns an `HttpClient` that copes with the networks real users have. Build one client per concern (metadata, streaming, downloads) so they do not share connections; the factory makes that cheap.

```csharp
var client = ResilientHttp.Create(timeout: TimeSpan.FromSeconds(20));                       // defaults
var media = ResilientHttp.Create(options: new ResilientHttpOptions
{
    UseQuic = () => Preferences.Default.Get("useQuic", true),                              // read on every request
#if ANDROID
    QuicTransport = new CronetHttpHandler(),                                               // Android only (MyToolkit.Platforms.Android)
#endif
});
```

What every client does:
- **gzip and healthy pooling.** Idle connections retire after 30 s and live at most 10 min, so a stale one is rarely reused and DNS is re-resolved now and then.
- **Happy Eyeballs, never one slow address.** `HappyEyeballsConnector` starts IPv6 and IPv4 addresses alternating (IPv6 first), begins the next address after 250 ms while the earlier ones keep going, gives each attempt 4 s, and takes the first to connect. A dead address (a VPN IPv6 route, a CDN node that is down) costs a fraction of a second, not the OS connect timeout. A host that failed to resolve is not looked up again for a second; only 'host not found' is remembered.
- **One transport, no fallback.** `UseQuic` decides: on, an https GET without a body goes over HTTP/3 and waits at most `QuicTimeout` (8 s) for the response headers, then fails; off, everything goes over TCP and waits at most `HeaderTimeout` (10 s, null or zero = off) for the response headers; the response body is never limited and a large request body is not timed. A failure is reported, never retried on the other transport. A platform with no HTTP/3 stack stays on TCP.
- **Stale connection retry.** A pooled connection the server had closed is retried once on a fresh one, for requests that can be sent again (no body, bytes or JSON).
- **`ResilientHttp.NoReplay`.** Set it as a request option to opt a request out of the stale-connection retry.
- **`IQuicSessionReset`.** A `QuicTransport` that implements it is told to drop its HTTP/3 session when a request times out.
- **Cronet resets.** `CronetHttpHandler` keeps one engine per host; after a dead-session error it retires that engine (a new one serves new requests, at most once per host per 5 s) and shuts the old one down when its last request ends, so dispose every response. It also resets all engines when the device changes network (needs `NetworkStatus` resolved).
- **`SingleFlight<T>` cancellable overload.** `GetOrRunAsync(key, work, cancellationToken)` cancels the shared work once every waiter has cancelled; do not mix it with the plain overload on one key.

| Option | Does |
|---|---|
| `UseQuic` | On: eligible requests use HTTP/3. Off: TCP. Read per request. |
| `QuicTransport` | Carries HTTP/3 where .NET has no QUIC (Android). The app owns and may share it. On Android pass the toolkit's `CronetHttpHandler` (Chrome's network stack, embedded: no Play Services needed). |
| `ShouldTryQuic` | Narrows which requests may use HTTP/3 when it is on (all https GETs by default). |
| `Log`, `QuicTimeout`, `HeaderTimeout` | Logging (default: `AppLogger` if the app has one), the HTTP/3 header wait and the TCP header wait. |

All of it is platform-free and unit-tested without a network (fake handlers, injected clock). `INetworkStatus` (online, unmetered) lives beside it.

## Images and the Windows tray icon

**`ImageShrinker`** shrinks a downloaded image in place (longest side 640 px by default), because the platforms decode an image at its full size and a screen of large covers costs memory. Hand it to `ImageDiskCache` and every file it saves is shrunk first; on iOS it leaves the file alone.

```csharp
services.AddSingleton(provider => new ImageDiskCache(
    ResilientHttp.Create(), Path.Combine(FileSystem.CacheDirectory, "covers"), 40L * 1024 * 1024,
    provider.GetRequiredService<AppLogger>().LogWarning, ImageShrinker.ShrinkAsync));   // or a lambda with your own max size: path => ImageShrinker.ShrinkAsync(path, 480)
```

**`WindowsTrayIcon`** (Windows) puts the exe's icon in the notification area. You describe the menu and receive clicks; `Dispose` removes the icon, so dispose it when the window closes.

```csharp
enum TrayCommand : uint { Show = 1, Quit }

var tray = new WindowsTrayIcon(hwnd, "MyApp",
    [new TrayMenuItem((uint)TrayCommand.Show, Localizer.Get("Tray_Show")), TrayMenuItem.Separator, new TrayMenuItem((uint)TrayCommand.Quit, Localizer.Get("Tray_Quit"))],
    onClick: () => { },                 // a single left click
    onDoubleClick: () => manager.ShowMain(),
    onMenuCommand: id => { if ((TrayCommand)id == TrayCommand.Quit) manager.Quit(); },
    logger);
tray.SetTip("MyApp - 3 items");         // the hover text, cut at 127 characters
window.Closed += (_, _) => tray.Dispose();
```

## Platform notes

- **Android:** `MainActivity : ToolkitActivity` is required. Set `options.Android.SnackbarAnchor` to keep toasts above a mini player. Activity-result flows (file pickers, delete consent) go through `IntentSenderLauncher`, which `ToolkitActivity` routes.
- **Android memory:** `UseMyToolkit` logs process memory every few minutes and on trim or low-memory signals, and collects the GC when running low, through MAUI's application lifecycle (the app's `MainApplication` stays stock). Free what rebuilds on demand by registering an `IMemoryReleasable`.
- **Windows:** unpackaged only. `UseMyToolkit` hooks the first window itself: it opens where and how big it was closed (`WindowPlacement.RestoreOrCenter`, default `options.Windows.DefaultSize`), is registered with `MainWindowSwitcher` (main window plus one replacement window, quit-versus-hide), and gets a tray icon with hide-on-close when the app sets `options.Windows.Tray` (`Menu`, `OnCommand`, `OnClick`, `HideOnClose`; `ShowCommand`/`QuitCommand` ids are handled by the toolkit, `MainWindowSwitcher.SetTrayTip` updates the tooltip). `options.Windows.OnMainWindowCreated` is for app-only add-ons. `AppTitleBar` draws the title bar from the colour tokens. Once launching, it also logs WinUI-internal failures (they fail-fast past .NET's handlers) and lets two harmless ones pass. Extra windows open through `MainWindowSwitcher.OpenReplacement(page, configure)` (it replaced `OpenReplacement(Window)`), which uses `GuardedWindow` (MAUI throws on a repeated Activated/Deactivated); use `GuardedWindow` for a main window that swaps with one.
- **iOS:** compiles; not run on a device so far.
- **Not supported:** Mac Catalyst.

## Where to put things

- Generic and used by an app: here. Anything with a brand, a domain term, authentication or business rules: in the app.
- UI copy goes through a provider interface or a `Strings` key, never a literal.
- A file with no MAUI type goes into `PlatformFree.props` so Core and tests can use it.
- New toolkit XAML namespaces need an `[assembly: XmlnsDefinition]` in `XmlnsDefinitions.cs`.
- Publishing: `publish-package.yml` packs and sends the version in the csproj to nuget.org on a push to `main` (a version already there is skipped; one that is out can only be hidden). Push only when asked; test it by building the app with `-p:UseMyToolkitProjectReference=true` (ZagrosTune) or a project reference.

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `NU1605 ... downgrade of Microsoft.Maui.Controls` | Pin `Microsoft.Maui.Controls` to 11.0.20 in the app |
| App exits right at start on Windows (0xC000027B) | A stage-2 startup check threw (a WinUI fail-fast, nothing is logged): run under a debugger and read the `MyToolkitConfigurationException` message, which lists every problem. Stage-1 failures surface at `Build()` |
| `Colour token 'X': 'XLight' is missing` | Merge `<tk:ToolkitColors />` first in `App.xaml`, or define the pair yourself |
| `Style 'BodyMedium' is missing` | Merge `<tk:ToolkitStyles />` after the colours |
| `MainActivity must derive from ToolkitActivity` | Change the base class of `MainActivity` |
| `UseMyToolkit was called twice` | Call it once, in `MauiProgram` |
| `XamlParseException ... StaticResource not found` for a toolkit style | `ToolkitStyles` must come after the colour dictionaries it uses |
| Detail box in the error page shows a default font | The app does not use `UseMyToolkit`: register the `OpenSansRegular` font alias yourself |
| `InvalidOperationException: The process has no package identity` in a debugger on Windows | Expected for an unpackaged app; first-chance only |
