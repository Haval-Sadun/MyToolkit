# MyToolkit · Services/Errors

The error model and the central exception sink.

| File | Types | Role |
|------|-------|------|
| `Exceptions.cs` | `AppException` | app-raised failure with a user-facing message |
| `ErrorHandler.cs` | `ErrorReport`, `ErrorHandler` | central sink: logs, shows a toast with **Details**, opens the report page on demand |
| `IErrorTextProvider.cs` | `IErrorTextProvider` | app-implemented localized copy for the error UI |
| `IErrorToastPresenter.cs` | `IErrorToastPresenter`, `NoOpErrorToastPresenter` | how the toast is shown (app-supplied; no-op when none) |
| `IErrorPageTheme.cs`, `ResourceDictionaryErrorPageTheme.cs` | `IErrorPageTheme` | colours of the report page |

## How an end app wires it up

`ErrorHandler` depends on `AppLogger` (toolkit) and `IErrorTextProvider` (yours). Register the error pipeline first in `MauiProgram.cs`, because `ToolkitViewModel.RunSafeAsync` resolves `ErrorHandler` through the service locator on any throw:

```csharp
builder.Services.AddSingleton<AppLogger>();
builder.Services.AddSingleton<IErrorTextProvider, AppErrorText>();
builder.Services.AddSingleton<IErrorPageTheme, ResourceDictionaryErrorPageTheme>();
builder.Services.AddSingleton<IErrorToastPresenter, AppErrorToastPresenter>();
builder.Services.AddSingleton<ErrorHandler>();
```

Implement `IErrorTextProvider` once per app, pulling from your localization layer:

```csharp
public sealed class AppErrorText : IErrorTextProvider
{
    public string ErrorReportTitle => Localizer.Get("Error_ReportTitle");
    public string CopyDetails      => Localizer.Get("Error_CopyDetails");
    public string Copied           => Localizer.Get("Error_Copied");
    public string Close            => Localizer.Get("Common_Close");
    public string UnexpectedError  => Localizer.Get("Error_Generic");
    public string NetworkError     => Localizer.Get("Error_Network");
    public string TimeoutError     => Localizer.Get("Error_Timeout");
    public string ErrorToastTitle  => Localizer.Get("Error_ToastTitle");
    public string TraceLabel(string id, string time) => $"{id} • {time}";
}
```

## Using it from app code

**Send any caught exception to the sink:**

```csharp
try { await DoWork(); }
catch (Exception ex) { await _errorHandler.HandleAsync(ex, context: "sync feed"); }
```

**Raise an app-level failure** whose message the user should see:

```csharp
throw new AppException(Localizer.Get("Profile_SaveFailed"));
```

`HandleSilent(ex, context)` logs with full detail and shows no UI, for unrecoverable background failures.
