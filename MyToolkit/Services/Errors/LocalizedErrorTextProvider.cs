using MyToolkit.Localization;

namespace MyToolkit.Services.Errors;

/// <summary>The default <see cref="IErrorTextProvider"/>: English text built in, each overridable (and translatable) by the app's own string under the same <c>Toolkit_Error_*</c> key. An app with its own wording calls <c>o.UseErrorText&lt;T&gt;()</c> instead.</summary>
public sealed class LocalizedErrorTextProvider : IErrorTextProvider
{
    public const string ReportTitleKey = "Toolkit_Error_ReportTitle";
    public const string TechnicalDetailsKey = "Toolkit_Error_TechnicalDetails";
    public const string CopyDetailsKey = "Toolkit_Error_CopyDetails";
    public const string CopiedKey = "Toolkit_Error_Copied";
    public const string CloseKey = "Toolkit_Error_Close";
    public const string BrandingKey = "Toolkit_Error_Branding";
    public const string UnexpectedKey = "Toolkit_Error_Unexpected";
    public const string NetworkKey = "Toolkit_Error_Network";
    public const string TimeoutKey = "Toolkit_Error_Timeout";
    public const string ToastTitleKey = "Toolkit_Error_ToastTitle";
    public const string DetailsButtonKey = "Toolkit_Error_DetailsButton";

    /// <summary>A format string: {0} is the trace id, {1} the local time.</summary>
    public const string TraceLabelKey = "Toolkit_Error_TraceLabel";

    /// <summary>Every key this provider reads, with the English text used when the app has none.</summary>
    public static readonly IReadOnlyDictionary<string, string> Defaults = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>
    {
        [ReportTitleKey] = "Something went wrong",
        [TechnicalDetailsKey] = "Technical details",
        [CopyDetailsKey] = "Copy",
        [CopiedKey] = "Copied ✓",
        [CloseKey] = "Close",
        [BrandingKey] = "ERROR CAPTURE",
        [UnexpectedKey] = "Something went wrong.",
        [NetworkKey] = "No connection. Check your internet and try again.",
        [TimeoutKey] = "That took too long. Try again.",
        [ToastTitleKey] = "Error",
        [DetailsButtonKey] = "Details",
        [TraceLabelKey] = "Trace {0} • {1}",
    });

    /// <summary>Every key this provider reads.</summary>
    public static IEnumerable<string> Keys => Defaults.Keys;

    public string ErrorReportTitle => Text(ReportTitleKey);

    public string TechnicalDetailsLabel => Text(TechnicalDetailsKey);

    public string CopyDetails => Text(CopyDetailsKey);

    public string Copied => Text(CopiedKey);

    public string Close => Text(CloseKey);

    public string BrandingText => Text(BrandingKey);

    public string UnexpectedError => Text(UnexpectedKey);

    public string NetworkError => Text(NetworkKey);

    public string TimeoutError => Text(TimeoutKey);

    public string ErrorToastTitle => Text(ToastTitleKey);

    public string ErrorDetailsButton => Text(DetailsButtonKey);

    public string TraceLabel(string traceId, string timestampLocal) => string.Format(System.Globalization.CultureInfo.CurrentUICulture, Text(TraceLabelKey), traceId, timestampLocal);

    // A missing key comes back from the Localizer as itself; an empty string counts as missing.
    private static string Text(string key) => Localizer.Get(key) is { Length: > 0 } text && text != key ? text : Defaults[key];
}
