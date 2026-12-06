# MyToolkit

An opinionated .NET MAUI base layer for new apps. You reference it, make one call (`builder.UseMyToolkit(...)`) and get navigation, popups, controls, error handling, logging, theme, localization, storage and crash diagnostics. It is **not** a menu of optional helpers: the app follows its conventions, and a startup check tells you in one message everything that is not set up correctly.

Targets: `net11.0-android`, `net11.0-ios`, `net11.0-windows10.0.19041.0`, plus a platform-free `net11.0` (no MAUI; for a Core project and unit tests). Version 2.0.0. The living reference app is ZagrosTune (`../../ZagrosTune`).

## Contents

1. [Start a new app in 10 minutes](#start-a-new-app-in-10-minutes)
2. [What UseMyToolkit does](#what-usemytoolkit-does)
3. [Options reference](#options-reference)
4. [What the startup check verifies](#what-the-startup-check-verifies)
5. [Conventions the app follows](#conventions-the-app-follows)
6. [What you get, by area](#what-you-get-by-area)
7. [Swipe gestures](#swipe-gestures)
8. [Platform notes](#platform-notes)
9. [Where to put things](#where-to-put-things)
10. [Troubleshooting](#troubleshooting)

## Start a new app in 10 minutes

Created from `dotnet new maui`. The steps were run against a throwaway blank app (Windows run, Android build) that referenced the source project; `GlobalUsings.cs` was not part of that run.

### 1. Project file

Reference MyToolkit and pin the same MAUI version it uses (a lower `Microsoft.Maui.Controls` fails restore with NU1605):

```xml
<ItemGroup>
    <PackageReference Include="Microsoft.Maui.Controls" Version="11.0.10" />
    <!-- 2.0.0 is not published yet: until it is, use the ProjectReference below. -->
    <PackageReference Include="Haval.MyToolkit" Version="2.0.0" />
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
- Registers the UXDivers popup host, the embedded fonts (OpenSans Regular and Semibold as `OpenSansRegular` / `OpenSansSemibold`, Material Icons as `MaterialIcons`; constants in `ToolkitFonts`) and initializes `Localizer` with `Strings` (and `StringsVariant`).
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
| `LogExport` | app name only | `LogExporterOptions`: extra event tags and files for the log export |
| `FlatEntries` | `true` | Removes the native Entry underline/border |
| `PopToRootOnTabReselect` | `true` | Android: tapping the tab already showing pops it to its root |
| `HookUnhandledExceptions` | `true` | Logs and flushes unhandled exceptions |
| `CrashTrail` | `true` | Breadcrumb file `crash-trail.log`; `{APPNAME}_TRAIL=0` turns it off |
| `ColorTokens` | the 14 required | Tokens that must exist as `{Token}Light` / `{Token}Dark`; add your own to have them checked too |
| `Validate` | none | Your own checks: add a message per problem to the list |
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
- **Logging:** `AppLogger` (size-rotated `app.log`, persistent `errors.log`); `LogEvent("area.name", ("key", value))` for structured lines; `SilentFailure.Log` for best-effort work; never log full URLs, cookies or tokens.
- **Registration:** `[Singleton]` / `[Transient]` on the class; `ServiceAssemblies` finds it.
- **Colours:** controls read `ThemeColors.Set(target, property, "Token")` which binds `{Token}Light` / `{Token}Dark`; the app supplies the tokens (or uses `ToolkitColors`).
- **Wide layouts:** `Breakpoints.Wide` (900 dip, by width, not orientation); `AdaptiveMasterDetailView` + `InlinePanes` for master-detail; anything that should hide while a detail pane is inline sets `InlinePanes.HideWhenInlined`.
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
| Gestures | `SwipeGesture`, `SwipeRules`, `SwipeAnimator`, `SwipeHint`, `PropertyChangeWait` (see Swipe gestures) |
| Settings hub | `SettingsSection`, `SettingsHubViewModel`, `SettingsHubPage`, `SettingsSectionPage`, `SettingsSectionNavigator` |
| Theme | `ToolkitColors`, `ToolkitStyles`, `ThemeColors`, `Motion`, `Breakpoints`, `AdaptiveGrid`, `Direction` |
| Localization | `Localizer`, `{loc:Localize}`, `LanguageCatalog`, `LanguageSettings` |
| Errors | `AppException`, `ErrorHandler`, `IErrorTextProvider` / `LocalizedErrorTextProvider`, `IErrorToastPresenter`, `IErrorPageTheme` |
| Logging and diagnostics | `AppLogger`, `LogExporter`, `LogEvents`, `SilentFailure`, `Perf`, `CrashTrail`, `CrashReport`, `MiniDumpReader`, `AppExitReporter`, memory monitors, `Experiments`, `UiWatchdog` |
| Storage | `ITextStorage`, `ISheetPreferences`, `IPreferenceStore`, `SqliteBackup`, `SqliteSchemaUpgrader`, `ImageDiskCache`, `CachedImageConverter` |
| Concurrency and collections | `OrderedTaskQueue`, `SingleFlight<T>`, `CancellableLoad`, `BackgroundTaskTracker`, `BulkObservableCollection<T>`, `WeakList<T>`, `BatchedFill`, LRU types |
| Platform | `ToolkitActivity`, `IntentSenderLauncher` (Android); `AppTitleBar`, `WindowPlacement`, `MainWindowSwitcher` (Windows) |

The platform-free subset (the files listed in `PlatformFree.props`) compiles for plain `net11.0`, so a Core project can use `AppLogger`, `Localizer`, the storage and concurrency types, and test them without MAUI.

## Swipe gestures

A swipe that follows the finger and then skips, dismisses or snaps back (a player page, a mini player, a card) is built from the parts in `MyToolkit.Gestures`; do not copy a pan handler into a page.

| Part | Does |
|---|---|
| `SwipeGesture` | The state of one swipe (platform-free): totals, axis lock, velocity at release, the point-of-no-return tick. Feed it every pan event; it returns a `SwipeStep` (`Started`, `Moved`, `Released`, `Canceled`). |
| `SwipeRules` | The numbers as a record with defaults (axis lock 12 dip, flick 600 dip/s, follow 0.6, commit 22% of the extent, at least 80 dip). `Follow`, `CommitDistance`, `ShouldCommit` and `Progress` are pure. Pass your own record to tune. |
| `SwipeAnimator` | Over the views the drag moved: `SlideSwapAsync` (leave, swap, enter), `SlideOffAsync`, `RestAsync` (snap back), `Reset`, `CancelAll`. All honour `Motion.Reduced`. |
| `SwipeHint` | The skip glyph at the edge the view is dragged away from. `Show(HintSide, glyph, progress)` with a physical side; `Filled="False"` for the glyph alone. |
| `PropertyChangeWait` | `UntilAsync` waits (with a timeout) for the model to show the new content before sliding it in. |
| `SwipeGestureExtensions` | `gesture.Update(PanUpdatedEventArgs)` and `gesture.TickWhenCrossed(reached)` (haptic). |

The page keeps only what is its own: which views move, what a commit does, which sides are valid.

```xml
<Grid.GestureRecognizers>
    <PanGestureRecognizer PanUpdated="OnPanUpdated" />
</Grid.GestureRecognizers>
<tk:SwipeHint x:Name="Hint" Margin="20,0" />
```

```csharp
private static readonly SwipeRules Rules = SwipeRules.Default;
private readonly SwipeGesture _gesture = new(Rules);
private readonly VisualElement[] _targets;   // the views that follow the finger, set after InitializeComponent
private bool _settling;

private async void OnPanUpdated(object? sender, PanUpdatedEventArgs e)
{
    if (_settling)
        return;

    switch (_gesture.Update(e))
    {
        case SwipeStep.Started:
            SwipeAnimator.CancelAll(_targets);
            break;

        case SwipeStep.Moved:
            if (_gesture.Axis == SwipeAxis.Horizontal)
                Follow(_gesture.X);

            break;

        case SwipeStep.Released:
            await FinishAsync();
            break;

        case SwipeStep.Canceled:
            await RestAsync();
            break;
    }
}

private void Follow(double dx)
{
    var width = Math.Max(1, Width);
    var progress = SwipeRules.Progress(dx, Rules.CommitDistance(width));
    var offset = Rules.Follow(dx, canSwipe: true, width);
    foreach (var target in _targets)
        target.TranslationX = offset;

    Hint.Show(dx < 0 ? HintSide.Right : HintSide.Left, dx < 0 ? Icons.SkipNext : Icons.SkipPrevious, progress);
    _gesture.TickWhenCrossed(progress >= 1);
}

private async Task FinishAsync()
{
    var release = _gesture.Release;
    if (_gesture.Axis == SwipeAxis.Horizontal && Rules.ShouldCommit(Math.Abs(release.X), release.VelocityAlongX, Rules.CommitDistance(Width)))
        await SkipAsync(release.X < 0);
    else
        await RestAsync();
}

private async Task SkipAsync(bool towardsNext)
{
    _settling = true;
    try
    {
        Hint.Hide();
        await SwipeAnimator.SlideSwapAsync(_targets, Math.Max(1, Width), towardsNext, async () =>
        {
            var before = _viewModel.CurrentKey;
            _viewModel.Next();
            await PropertyChangeWait.UntilAsync(_viewModel, nameof(_viewModel.CurrentKey), () => _viewModel.CurrentKey != before, SwipeAnimator.ContentChangeTimeoutMilliseconds);
        });
    }
    finally
    {
        SwipeAnimator.Reset(_targets);
        Hint.Hide();
        _settling = false;
    }
}

private async Task RestAsync()
{
    Hint.Hide();
    if (!await SwipeAnimator.RestAsync(_targets))
        SwipeAnimator.Reset(_targets);
}
```

Rules to keep:
- Never pass a view you reset conditionally (a root that was opened by a drag) to `Reset` or `CancelAll`; handle it in the page, as `PlayerPage` does with `RootGrid`.
- A vertical axis works the same way: read `release.Y` and `release.VelocityAlongY`, and pick the distance for each direction (`PlayerPage` has minimize and open-queue).
- A drag that is not a pan (a sheet moved by `DragToDismissBehavior`) can still share the tick: call `ResetCross()` when it starts, then `TickWhenCrossed`.
- The page owns `_settling` so a new swipe cannot start mid-animation.
- References: `PlayerPage` and `MiniPlayerView` in ZagrosTune; tests in `SwipeGestureTests`, `SwipeRulesTests` and `PropertyChangeWaitTests`.

## Platform notes

- **Android:** `MainActivity : ToolkitActivity` is required. Set `options.Android.SnackbarAnchor` to keep toasts above a mini player. Activity-result flows (file pickers, delete consent) go through `IntentSenderLauncher`, which `ToolkitActivity` routes.
- **Windows:** unpackaged only. `MainWindowSwitcher` (main window plus one replacement window, quit-versus-hide) is registered; the app calls `AttachMain(window)` from its `OnWindowCreated` hook. `AppTitleBar` draws the title bar from the colour tokens; `WindowPlacement.CenterAtSize` opens centered.
- **iOS:** compiles; not run on a device so far.
- **Not supported:** Mac Catalyst.

## Where to put things

- Generic and used by an app: here. Anything with a brand, a domain term, authentication or business rules: in the app.
- UI copy goes through a provider interface or a `Strings` key, never a literal.
- A file with no MAUI type goes into `PlatformFree.props` so Core and tests can use it.
- New toolkit XAML namespaces need an `[assembly: XmlnsDefinition]` in `XmlnsDefinitions.cs`.
- Never publish or pack the library unless asked; test it by building the app with `-p:UseMyToolkitProjectReference=true` (ZagrosTune) or a project reference.

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `NU1605 ... downgrade of Microsoft.Maui.Controls` | Pin `Microsoft.Maui.Controls` to 11.0.10 in the app |
| App exits right at start on Windows (0xC000027B) | A stage-2 startup check threw (a WinUI fail-fast, nothing is logged): run under a debugger and read the `MyToolkitConfigurationException` message, which lists every problem. Stage-1 failures surface at `Build()` |
| `Colour token 'X': 'XLight' is missing` | Merge `<tk:ToolkitColors />` first in `App.xaml`, or define the pair yourself |
| `Style 'BodyMedium' is missing` | Merge `<tk:ToolkitStyles />` after the colours |
| `MainActivity must derive from ToolkitActivity` | Change the base class of `MainActivity` |
| `UseMyToolkit was called twice` | Call it once, in `MauiProgram` |
| `XamlParseException ... StaticResource not found` for a toolkit style | `ToolkitStyles` must come after the colour dictionaries it uses |
| Detail box in the error page shows a default font | The app does not use `UseMyToolkit`: register the `OpenSansRegular` font alias yourself |
| `InvalidOperationException: The process has no package identity` in a debugger on Windows | Expected for an unpackaged app; first-chance only |
