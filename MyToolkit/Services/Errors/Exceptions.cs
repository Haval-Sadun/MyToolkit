namespace MyToolkit.Services.Errors;

/// <summary>
/// Base for application-raised exceptions. Carries a user-facing message that is shown
/// in the error toast. The central <see cref="ErrorHandler"/> always shows the full
/// report on demand — no severity classification needed.
/// </summary>
/// <example>
/// Throw it from app logic when you want the central handler to take over:
/// <code>
/// throw new AppException(_text.Get("Profile_SaveFailed"));
/// </code>
/// </example>
public class AppException : Exception
{
    /// <summary>Message safe to show the user (already localized by the caller).</summary>
    public string UserMessage { get; }

    public AppException(string userMessage, Exception? inner = null)
        : base(userMessage, inner)
    {
        UserMessage = userMessage;
    }
}
