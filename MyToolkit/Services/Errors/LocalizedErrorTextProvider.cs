using MyToolkit.Localization;

namespace MyToolkit.Services.Errors;

/// <summary>The default <see cref="IErrorTextProvider"/>: every text comes from the app's strings under a <c>Toolkit_Error_*</c> key (UseMyToolkit checks they exist). An app with its own wording calls <c>o.UseErrorText&lt;T&gt;()</c> instead.</summary>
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

    /// <summary>Every key this provider reads.</summary>
    public static readonly string[] Keys = [ReportTitleKey, TechnicalDetailsKey, CopyDetailsKey, CopiedKey, CloseKey, BrandingKey, UnexpectedKey, NetworkKey, TimeoutKey, ToastTitleKey, DetailsButtonKey, TraceLabelKey];

    public string ErrorReportTitle => Localizer.Get(ReportTitleKey);

    public string TechnicalDetailsLabel => Localizer.Get(TechnicalDetailsKey);

    public string CopyDetails => Localizer.Get(CopyDetailsKey);

    public string Copied => Localizer.Get(CopiedKey);

    public string Close => Localizer.Get(CloseKey);

    public string BrandingText => Localizer.Get(BrandingKey);

    public string UnexpectedError => Localizer.Get(UnexpectedKey);

    public string NetworkError => Localizer.Get(NetworkKey);

    public string TimeoutError => Localizer.Get(TimeoutKey);

    public string ErrorToastTitle => Localizer.Get(ToastTitleKey);

    public string ErrorDetailsButton => Localizer.Get(DetailsButtonKey);

    public string TraceLabel(string traceId, string timestampLocal) => Localizer.Format(TraceLabelKey, traceId, timestampLocal);
}
