using Android.OS;
using Android.Views;
using AndroidX.Activity;
using MyToolkit.Controls;
using MyToolkit.Localization;
using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Services.Popups;
using MyToolkit.Services.Toasts;

namespace MyToolkit.Platforms.Android;

/// <summary>The base of an app's MainActivity: back on the app's first screen asks for a second press within two seconds before it leaves (<see cref="ConfirmExitOnBack"/>), Shell's tab bar gets its system-bar inset, sideways drags over a SegmentedControl are followed before any child can take them, and <see cref="IntentSenderLauncher"/> gets its results. UseMyToolkit checks that the activity derives from it.</summary>
public abstract class ToolkitActivity : MauiAppCompatActivity
{
    private PopupBackCallback? _popupBack;
    private ExitGuardCallback? _exitGuard;
    private OverlayBackCallback? _overlayBack;
    private static OverlayBackCallback? _overlay;

    /// <summary>Back goes to this first (after open sheets) while an app layer that is no page, such as a full-screen player, is up: it returns true when it took the press. Null when no layer is up.</summary>
    public static void SetOverlayBack(Func<bool>? handler)
    {
        if (_overlay is { } callback)
        {
            callback.Handler = handler;
            callback.Enabled = handler is not null;
        }
    }

    /// <summary>True (the default): a back press that would leave the app shows a hint first, and only a second press within two seconds leaves. Override with false to leave at once.</summary>
    protected virtual bool ConfirmExitOnBack => true;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Added before MAUI's own callback, so it is asked last: only a press nothing else handled reaches it.
        if (ConfirmExitOnBack)
        {
            _exitGuard = new ExitGuardCallback(this);
            OnBackPressedDispatcher.AddCallback(this, _exitGuard);
        }

        base.OnCreate(savedInstanceState);
        _overlayBack = new OverlayBackCallback();
        _overlay = _overlayBack;
        OnBackPressedDispatcher.AddCallback(this, _overlayBack);
        // Back closes an open sheet or dialog first; the page under it never sees that press.
        _popupBack = new PopupBackCallback();
        OnBackPressedDispatcher.AddCallback(this, _popupBack);
        // Android 15/16 edge-to-edge leaves Shell's TabBar unpadded against the system nav bar otherwise: MAUI never applies that inset to the native BottomNavigationView itself.
        ShellTabBarInsetFix.Install(this);
    }

    /// <summary>When the last finger went down (Environment.TickCount64).</summary>
    internal static long LastTouchTick;

    /// <summary>Between OnStart and OnStop: the user sees the app.</summary>
    internal static volatile bool IsOnScreen;

    /// <summary>True when no finger has gone down for <paramref name="time"/>: a moment for work that holds the UI thread.</summary>
    public static bool IsQuietFor(TimeSpan time) => System.Environment.TickCount64 - LastTouchTick >= time.TotalMilliseconds;

    protected override void OnStart()
    {
        base.OnStart();
        IsOnScreen = true;
    }

    protected override void OnStop()
    {
        IsOnScreen = false;
        base.OnStop();
    }

    private static long _touchLoggedAt;
    private static int _touchesSince;

    public override bool DispatchTouchEvent(MotionEvent? e)
    {
        LogTouch(e);
        // A press outside an open Bubble closes it; the touch itself carries on to its target.
        if (e is not null)
            Bubble.OnTouch(e);

        // The router also notes where each touch went down, for the edge back gesture.
        if (e is not null && SegmentSwipeRouter.Handle(this, e, cancel => base.DispatchTouchEvent(cancel)))
            return true;

        return base.DispatchTouchEvent(e);
    }

    // One line per 10 s: when touches seem dead, the log shows whether the window still received them.
    private void LogTouch(MotionEvent? e)
    {
        if (e?.ActionMasked != MotionEventActions.Down)
            return;

        LastTouchTick = System.Environment.TickCount64;

        _touchesSince++;
        var now = System.Environment.TickCount64;
        if (now - _touchLoggedAt < 10_000)
            return;

        _touchLoggedAt = now;
        ServiceHelper.GetSafe<AppLogger>()?.LogEvent("ui.touch_down", ("count", _touchesSince), ("focus", HasWindowFocus));
        _touchesSince = 0;
    }

    protected override void OnDestroy()
    {
        // Unloaded is not guaranteed on teardown; an open Bubble would keep this activity's views alive.
        Bubble.Hide(null);
        _popupBack?.Detach();
        _popupBack = null;
        _overlayBack?.Remove();
        if (ReferenceEquals(_overlay, _overlayBack))
            _overlay = null;

        _overlayBack = null;
        _exitGuard?.Remove();
        _exitGuard = null;
        ShellTabBarInsetFix.Uninstall(this);

        // A rotation or theme change recreates the activity and the result still arrives; only a real finish drops it.
        if (IsFinishing)
            IntentSenderLauncher.CancelAll();

        base.OnDestroy();
    }

    protected override void OnActivityResult(int requestCode, global::Android.App.Result resultCode, global::Android.Content.Intent? data)
    {
        if (IntentSenderLauncher.OnActivityResult(requestCode, resultCode))
            return;

        base.OnActivityResult(requestCode, resultCode, data);
    }

    private sealed class ExitGuardCallback(ToolkitActivity activity) : OnBackPressedCallback(true)
    {
        private const long WindowMs = 2000;

        private long _firstPress;

        public override void HandleOnBackPressed()
        {
            var now = System.Environment.TickCount64;
            if (_firstPress != 0 && now - _firstPress <= WindowMs)
            {
                _firstPress = 0;
                // Off for this one dispatch, so the press falls through to the system's own leave.
                Enabled = false;
                activity.OnBackPressedDispatcher.OnBackPressed();
                Enabled = true;
                return;
            }

            _firstPress = now;
            var hint = Localizer.Get("Common_PressBackAgain");
            AppToast.Show(string.IsNullOrEmpty(hint) || hint == "Common_PressBackAgain" ? "Press back again to exit" : hint, duration: TimeSpan.FromMilliseconds(WindowMs));
        }
    }

    private sealed class OverlayBackCallback : OnBackPressedCallback
    {
        public OverlayBackCallback() : base(false)
        {
        }

        public Func<bool>? Handler { get; set; }

        public override void HandleOnBackPressed()
        {
            if (Handler?.Invoke() == true)
                return;

            // Nothing took it: off for this one dispatch so the press falls through to the next callback.
            Enabled = false;
            Handler = null;
        }
    }

    private sealed class PopupBackCallback : OnBackPressedCallback
    {
        public PopupBackCallback() : base(PopupPresenter.AnyOpen) => PopupPresenter.OpenChanged += Sync;

        public void Detach()
        {
            PopupPresenter.OpenChanged -= Sync;
            Remove();
        }

        public override void HandleOnBackPressed() => PopupPresenter.TryCloseTop();

        private void Sync() => Enabled = PopupPresenter.AnyOpen;
    }
}
