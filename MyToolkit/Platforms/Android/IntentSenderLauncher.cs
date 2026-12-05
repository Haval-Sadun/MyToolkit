using Android.App;
using Android.Content;
using MyToolkit.Threading;

namespace MyToolkit.Platforms.Android;

/// <summary>Awaits a system consent screen launched from an <see cref="IntentSender"/> (e.g. MediaStore's delete request). <see cref="ToolkitActivity"/> forwards its activity results here.</summary>
public static class IntentSenderLauncher
{
    private const int RequestCodeBase = 0x5A00;

    private static readonly Dictionary<int, TaskCompletionSource<bool>> Pending = [];
    private static int _nextRequestCode = RequestCodeBase;

    /// <summary>True when the user confirmed (RESULT_OK).</summary>
    public static Task<bool> LaunchAsync(IntentSender sender) => UiThread.InvokeAsync(() =>
    {
        var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("No current Activity to launch the consent screen from.");

        var requestCode = _nextRequestCode++;
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Pending[requestCode] = tcs;

        try
        {
            activity.StartIntentSenderForResult(sender, requestCode, null, 0, 0, 0);
        }
        catch
        {
            Pending.Remove(requestCode);
            throw;
        }

        return tcs.Task;
    });

    /// <summary>Completes every waiting request as declined — the activity is gone for good, so no result can arrive.</summary>
    public static void CancelAll()
    {
        foreach (var tcs in Pending.Values)
            tcs.TrySetResult(false);

        Pending.Clear();
    }

    /// <summary>Returns false for a request code this launcher didn't issue.</summary>
    public static bool OnActivityResult(int requestCode, Result resultCode)
    {
        if (!Pending.Remove(requestCode, out var tcs))
            return false;

        tcs.TrySetResult(resultCode == Result.Ok);
        return true;
    }
}
