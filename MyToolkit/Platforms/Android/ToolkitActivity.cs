using Android.OS;
using Android.Views;

namespace MyToolkit.Platforms.Android;

/// <summary>The base of an app's MainActivity: Shell's tab bar gets its system-bar inset and sideways drags over a SegmentedControl are followed before any child can take them. UseMyToolkit checks that the activity derives from it.</summary>
public abstract class ToolkitActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        // Android 15/16 edge-to-edge leaves Shell's TabBar unpadded against the system nav bar otherwise: MAUI never applies that inset to the native BottomNavigationView itself.
        ShellTabBarInsetFix.Install(this);
    }

    public override bool DispatchTouchEvent(MotionEvent? e)
    {
        // The router also notes where each touch went down, for the edge back gesture.
        if (e is not null && SegmentSwipeRouter.Handle(this, e, cancel => base.DispatchTouchEvent(cancel)))
            return true;

        return base.DispatchTouchEvent(e);
    }
}
