# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this project is

**MyToolkit** is an opinionated MAUI base library: the starting point for future apps. A new app should get navigation, popups, controls, error handling, logging, theme and storage from here instead of rebuilding them. It is not a menu of optional helpers — everything in it is meant to be used by the app that references it, and nothing stays in it that no app uses.

The only living consumer is `ZagrosTune` (`../../ZagrosTune`), via the nuget.org package, or `<ProjectReference>` while developing. KurdishConnect and SyriaBet are abandoned; their code was removed (recoverable from the `pre-cleanup` tag). No app-specific business logic, no authentication/current-user coupling, no hardcoded UI strings.

An app sets itself up with one call, `builder.UseMyToolkit(...)` (`Hosting/`), and follows the conventions in `README.md`, which is also the recipe for a new app. A startup check (`ToolkitChecks`) lists every setup mistake in one message. It is on nuget.org since 2.1.4: a push to `main` with a new `<Version>` publishes it (`.github/workflows/publish-package.yml`, Trusted Publishing, Windows runner), and a published version can only be hidden.

Target frameworks: `net11.0-android`, `net11.0-ios`, `net11.0-windows10.0.19041.0` (Mac Catalyst is not supported), and a platform-free `net11.0` (no MAUI): it compiles only the files listed in `PlatformFree.props` (each needs no MAUI type), so a plain `net11.0` project such as ZagrosTune.Core can use them and be unit-tested. A new file is MAUI-only until it is added to that list; `AppLogger`, `ServiceHelper` and `AppVersionSource` work in both (their MAUI parts sit under `#if MAUI_PLATFORM` / `AppLogger.Maui.cs`; a test double derives from `AppLogger` through its protected constructor, and the platform-free `ServiceHelper` is given its container with `ServiceHelper.Use`). One package, one id: the `net11.0` build is just another target of `Haval.MyToolkit`.

## Build commands

Build the library: `dotnet build MyToolkit.csproj` (all targets). There is no test project here: validation is building and running ZagrosTune. Everything in the platform-free `net11.0` build is unit-tested through ZagrosTune's test project (ZagrosTune.Core references this library).

Build ZagrosTune against this source (raise the version and push only when asked: that publishes):
```
dotnet build ..\..\ZagrosTune\src\ZagrosTune\ZagrosTune.csproj -f net11.0-android -p:UseMyToolkitProjectReference=true
dotnet test ..\..\ZagrosTune\tests\ZagrosTune.Tests\ZagrosTune.Tests.csproj -p:UseMyToolkitProjectReference=true
```

## Architecture

### Layer map

| Folder | Purpose |
|--------|---------|
| `Hosting/` | `UseMyToolkit` + `MyToolkitOptions` (the one entry point), `ToolkitChecks` (platform-free startup checks, unit-tested through ZagrosTune), `ToolkitStartup` (second stage on the first platform window), `ToolkitFonts` (embedded fonts, constants), `CrashHooks`, `DiagnosticsStartup`, `EntryChrome` |
| `ViewModels/` | MVVM base (`ToolkitViewModel`, `ILifecycleAware`, `ErrorReportViewModel`) |
| `Views/` | Page base (`ToolkitPage`) and shared screens (`ErrorReportPage`) |
| `Services/Errors/` | `AppException` + `ErrorHandler` (central exception sink: log, toast with Details, report page), `IErrorTextProvider`, `IErrorToastPresenter`, `IErrorPageTheme` |
| `Services/Navigation/` | `Navigator` — re-entrancy-guarded Shell nav wrapper; `TransientPageNavigation` — builds/pushes transient detail pages and disposes their VMs once popped (call `TransientPageNavigation.ReleasePopped` from `Shell.OnNavigated`); `MainShell` — the main window's Shell (safe with a second window open, unlike `Shell.Current`) |
| `Services/Net/` | `INetworkStatus`/`NetworkStatus` — online/unmetered over `Connectivity`, fail-open/fail-closed respectively; `ResilientHttp` (client factory), `ResilientHttpHandler` (one transport per request, HTTP/3 or TCP by the setting, no fallback; stale-connection retry), `HappyEyeballsConnector` — all platform-free |
| `Services/Net/` (more) | `LoopbackServer` (free-port loopback listener), `HttpByteRange` (range parsing and ranged copy), `IQuicSessionReset` (a QUIC transport's session reset) — platform-free |
| `Services/Beam/` | `BeamProtocol`/`BeamSender`/`BeamReceiver`/`BeamLink` — code-protected file transfer on the local network; the protocol's tag keeps apps apart and wire-compatible — platform-free |
| `Services/Qr/`, `Services/Updates/` | `QrImage` (QRCoder), `IQrScanner`; `UpdateService` (MAUI) over `GithubReleaseChecker` and `ResumableDownloader` (platform-free). Android needs a `{package}.fileprovider` FileProvider and the install-packages permission |
| `Controls/Bubble*`, `MarkTrack` | `Bubble` presenter (window-root overlay; Android outside touches arrive via `ToolkitActivity`), `BubbleView`, `MarkTrack` + platform-free `MarkLayout` |
| `Storage/DiskFileCache`, `Localization/EnglishTextCatalog`, `Logging/LogAreaFilter` | generic cache, English-message catalog and diagnostics area filter — platform-free |
| `Services/Popups/` | `IPopupPresenter` / `PopupPresenter` — all modal dialogs; `PopupTheme`/`PopupPalette` |
| `Services/Toasts/`, `Platforms/*/` | `AppToast` — swipe-dismissable `AndroidSnackbar` and `WindowsBanner` |
| `Services/Concurrency/` | `OrderedTaskQueue` (actor mailbox), `BackgroundTaskTracker` (owned fire-and-forget work), `SingleFlight<T>` (coalesces concurrent work per key; a cancellable overload cancels the work once every waiter left) — platform-free |
| `Services/` (root) | `ServiceHelper` (locator), `AppLogger` (rolling file log), `AppRestarter`, `LinkShare`, `Haptics`, `KeyboardDismiss`, `AppVersionSource` (the running version; on Windows the exe's product version), `BackgroundMemoryRelease` (releases every registered `IMemoryReleasable` 30 s after the app is backgrounded or on the OS trim signal; registered and hooked by UseMyToolkit) |
| `Platforms/Windows/` (window shell) | `WinUIUnhandled` (WinUI crash logging, hooked by UseMyToolkit), `GuardedWindow` (drops repeated Activated/Deactivated; used by `OpenReplacement`), `AppTitleBar` (app-drawn title bar from colour tokens), `WindowPlacement` (restores the last position/size/maximized, else centers at a size), `MainWindowSwitcher` (main window + one replacement window, quit-vs-hide flag, tray tip; registered and attached by UseMyToolkit's `Hosting/WindowsMainWindow`, configured through `options.Windows`: `DefaultSize`, `Tray`, `OnMainWindowCreated`) |
| `Platforms/Android/AndroidMemoryHooks` (memory logging and trim GC through the MAUI lifecycle, hooked by UseMyToolkit), `Platforms/Android/CronetHttpHandler`, `Platforms/Windows/WindowsTrayIcon`, `Storage/ImageShrinker` | `CronetHttpHandler`: HTTP/3 on Android through Chrome's network stack, pass as `ResilientHttpOptions.QuicTransport`; `WindowsTrayIcon`: notification-area icon with an app-described menu (`TrayMenuItem`); `ImageShrinker.ShrinkAsync`: shrinks a downloaded image in place, pass to `ImageDiskCache` |
| `Appearance/`, `Theme/ColorPalette.cs` | `ColorPaletteSet` (an app's colour themes, the saved choice, `ApplyTo` its colour dictionary at startup) and the Appearance settings section (colour theme + language rows, palette sheet, restart offer). Opt in with `o.UseAppearance(palettes, language, restartWarningKey)` (either may be null; `UseAppearance<TSection>` for your own section); themes are checked at startup (`ToolkitChecks.ColorThemes`), the `Toolkit_Appearance_*` strings have English defaults (`AppearanceKeys.English`, `Localizer.AddDefaults`) the app's resources override |
| `Backup/` | Backup and restore of an app's SQLite database and settings: `BackupServiceBase` (platform-free, tested) under the MAUI `BackupService` an app inherits (override the database, settings keys and optional `MergeAsync`), `BackupRestoreFlow`, `BackupView`/`BackupSection` (settings screen), the report, beam and link sheets, `BackupLink`, `IncomingBackup`/`IncomingBeam` + `BackupIntake`; `Platforms/Android/IncomingBackupReader`. Opt in with `o.UseBackup<T>()`; the `Toolkit_Backup_*` strings (`BackupKeys.Required`) are checked at startup |
| `Storage/` | `SqliteBackup`, `SqliteSchemaUpgrader` (`PRAGMA user_version` steps), `PreferenceSnapshot` + `IPreferenceStore`, `ImageDiskCache` — driver-agnostic ADO.NET, platform-free except `MauiPreferenceStore` |
| `Collections/` | `LeastRecentlyUsedTracker`, `LeastRecentlyUsedCache<T>` — not thread-safe by design |
| `Controls/` | Reusable controls (`IconButton`, `PillButton`, `FilterChip`, `SegmentedControl`, `SettingsRow`, `EdgeFade`, `DetailHeader` + `DetailTopBar`, `SkeletonBlock`, `BarChartView`, `EmptyStateView`, `MasterDetailView`, …) themed through `ThemeColors`: the app supplies `{Token}Light`/`{Token}Dark` colour resources (Material 3 roles) and the controls follow them |
| `Controls/Sheets/` | Bottom sheets: choice, toggle, options, chip; `SheetPresenterExtensions` (`ChooseAsync`, `ToggleAsync`, `PickActionAsync`, `RunActionAsync`) |
| `Gestures/` | `DragArea`: the one control for every swipe and drag (skip, dismiss, reveal, vertical hand-over); it owns the only pan on its `Source`, so never add a `PanGestureRecognizer` of your own. `DragRules` (platform-free: the numbers, `DragGesture`, `PanVelocityTracker`), `PropertyChangeWait`; split into `DragArea.Skip/Dismiss/Reveal.cs` (one class, `partial`) |
| `Theme/` | `ToolkitColors` / `ToolkitStyles` (default Material 3 tokens and the required styles, merged in App.xaml), `ThemeColors`, `Motion` (honours Android's "Remove animations"), `Breakpoints` (`Wide` = 900 dip, set by `options.WideFrom`, width not orientation), `Direction`, `UiThread` |
| `Localization/` | `Localizer`, `{loc:Localize}`, `LanguageCatalog`, `LanguageSettings` |
| `Logging/` | `LogExporter`, `ErrorLogParser`, log writer internals, crash reporting: `CrashTrail` (breadcrumb file, opened by `UseMyToolkit` unless `options.CrashTrail = false`), `CrashReport`, `MiniDumpReader` |
| `Diagnostics/`, `Platforms/*/` | `AppIdentity` (app name, `{APPNAME}_*` environment variables), `Experiments` (`{APPNAME}_EXPERIMENT` switches, Windows); `AppExitReporter` (why the previous process died: Android exit reasons, Windows crash event + dump + crash report) and `AndroidMemoryMonitor`/`WindowsMemoryMonitor`, called by the app |
| `Text/` | `ByteSize`, `TextFolding`, `ArabicScriptFold`, `KurdishTransliterator` |

### Key base classes

**`ToolkitViewModel`** (`ViewModels/ToolkitViewModel.cs`)
- `ObservableObject` base with `IsBusy`, `ErrorMessage`, `HasError`, `IsNotBusy`
- `RunSafeAsync()` — guarded async execution; routes failures to `ErrorHandler`
- Carries **no** auth or current-user state — apps subclass and add their own

**`ToolkitPage`** (`Views/ToolkitPage.cs`)
- `ContentPage` base that wires navigation lifecycle to the bound `ILifecycleAware` VM
- Handles iOS safe-area, Android edge-to-edge keyboard insets, bottom nav-bar inset
- `DisposeViewModelOnPop` (default `true`) — transient detail pages dispose their VM on back; tab-root pages set it to `false`

### Error pipeline

Any exception → `ErrorHandler.HandleAsync()`: logged in full (errors.log), then a brief toast with a **Details** action that opens `ErrorReportPage` (type, message, stack, inner chain, copy button). `AppException` carries a user-facing message. `IErrorTextProvider` supplies every localized string; the toolkit renders nothing hardcoded. Without `o.UseErrorText<T>()` the default `LocalizedErrorTextProvider` speaks English; an app string under a `Toolkit_Error_*` key overrides (and translates) each text.

### Services design rules

- **`Navigator`** — always use this, never call `Shell.Current.GoToAsync()` directly. Re-entrancy-guarded, UI-thread-safe, never throws (failures go to `AppLogger`).
- **`IPopupPresenter`** — single entry point for every dialog type (toast, alert, confirm, form, option sheet). No manual UXDivers wiring.
- **`AppLogger`** — size-rotated app log plus a persistent `errors.log`; sizes, memory lines and limits per app via `options.Logging` (`AppLoggerOptions`); routine lines go through `LogDetailEvent` (memory only); thread-safe; never throws.
- **`ServiceHelper.Get<T>()` / `GetSafe<T>()`** — last-resort locator when constructor DI is unavailable.

### What belongs here vs. in apps

**Belongs here:** generic MVVM scaffolding, cross-platform UI plumbing, error/navigation/popup/logging/storage infrastructure with no brand, domain or auth coupling.

**Stays in apps:** authentication, current-user model, business services, feature ViewModels/Pages, localized string resources, brand colours/styles.

### Extending the toolkit

1. It must be **generic** — zero references to app-specific types, strings or services.
2. Any UI copy goes through an injected provider interface (`IErrorTextProvider` is the pattern).
3. It must be used by ZagrosTune (or a future living app); unused code does not stay.
4. `ILifecycleAware` is the contract for VM navigation hooks; `ToolkitPage` calls it automatically.
5. A file with no MAUI type goes into `PlatformFree.props`.
