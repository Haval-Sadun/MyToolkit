using Android.OS;
using Android.Views;
using AndroidX.Activity;
using MyToolkit.Controls;
using MyToolkit.Localization;
using MyToolkit.Services.Popups;
using MyToolkit.Services.Toasts;

namespace MyToolkit.Platforms.Android;

/// <summary>The base of an app's MainActivity: back on the app's first screen asks for a second press within two seconds before it leaves (<see cref="ConfirmExitOnBack"/>), Shell's tab bar gets its system-bar inset, sideways drags over a SegmentedControl are followed before any child can take them, and <see cref="IntentSenderLauncher"/> gets its results. UseMyToolkit checks that the activity derives from it.</summary>
public abstract class ToolkitActivity : MauiAppCompatActivity
{
    private PopupBackCallback? _popupBack;
    private ExitGuardCallback? _exitGuard;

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
        // Back closes an open sheet or dialog first; the page under it never sees that press.
        _popupBack = new PopupBackCallback();
        OnBackPressedDispatcher.AddCallback(this, _popupBack);
        // Android 15/16 edge-to-edge leaves Shell's TabBar unpadded against the system nav bar otherwise: MAUI never applies that inset to the native BottomNavigationView itself.
        ShellTabBarInsetFix.Install(this);
    }

    public override bool DispatchTouchEvent(MotionEvent? e)
    {
        // A press outside an open Bubble closes it; the touch itself carries on to its target.
        if (e is not null)
            Bubble.OnTouch(e);

        // The router also notes where each touch went down, for the edge back gesture.
        if (e is not null && SegmentSwipeRouter.Handle(this, e, cancel => base.DispatchTouchEvent(cancel)))
            return true;

        return base.DispatchTouchEvent(e);
    }

    protected override void OnDestroy()
    {
        // Unloaded is not guaranteed on teardown; an open Bubble would keep this activity's views alive.
        Bubble.Hide(null);
        _popupBack?.Detach();
        _popupBack = null;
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
