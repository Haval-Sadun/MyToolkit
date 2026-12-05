using MyToolkit.Logging;
using MyToolkit.Services.Toasts;
using MyToolkit.Threading;

namespace MyToolkit.Services.Errors;

/// <summary>Shows errors as a non-blocking, swipe-dismissable toast; a details callback adds an action button that opens the full error report.</summary>
public sealed class AppToastErrorPresenter(AppLogger logger) : IErrorToastPresenter
{
    public Task ShowAsync(string title, string message, Action? onDetails = null, string detailsLabel = "Details")
    {
        UiThread.Post(async () =>
        {
            try
            {
                var text = string.IsNullOrWhiteSpace(message) ? title : $"{title}: {message}";
                var duration = TimeSpan.FromSeconds(onDetails is null ? 4 : 6);
                await AppToast.ShowAsync(text, duration, onDetails, detailsLabel);
            }
            catch (Exception ex)
            {
                // Last link in the error pipeline: swallow so error reporting can't itself throw.
                logger.LogErrorEvent("error_toast.present_failed", ex);
            }
        });

        return Task.CompletedTask;
    }
}
