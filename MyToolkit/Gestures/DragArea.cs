using System.Diagnostics;
using System.Windows.Input;
using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Theme;

namespace MyToolkit.Gestures;

/// <summary>What a drag does on a <see cref="DragArea"/>.</summary>
public enum DragKind
{
    /// <summary>Sideways: the marked views follow, a hint shows, a commit skips to the next or previous content.</summary>
    Skip,

    /// <summary>A view follows the finger and, far or fast enough, slides away.</summary>
    Dismiss,

    /// <summary>A hidden view follows the finger in and, far or fast enough, stays.</summary>
    Reveal,
}

/// <summary>How a drag ended.</summary>
public enum DragOutcome
{
    Ignored,
    Next,
    Previous,
    Cancelled,
    NoMore,
    Dismissed,
    Revealed,
}

public static class DragOutcomeNames
{
    /// <summary>The snake_case name used in log lines.</summary>
    public static string LogName(this DragOutcome outcome) => outcome switch
    {
        DragOutcome.Next => "next",
        DragOutcome.Previous => "previous",
        DragOutcome.Cancelled => "cancelled",
        DragOutcome.NoMore => "no_more",
        DragOutcome.Dismissed => "dismissed",
        DragOutcome.Revealed => "revealed",
        _ => "ignored",
    };
}

/// <summary>Raised when a pan begins; set <see cref="Cancel"/> to ignore the whole gesture (the screen is busy with something else).</summary>
public sealed class DragGestureStartingEventArgs : EventArgs
{
    public bool Cancel { get; set; }

    /// <summary>True when the platform router (see <see cref="DragArea.RoutedZone"/>) starts a sideways drag, false for the pan on the source.</summary>
    public bool IsRouted { get; init; }
}

/// <summary>What a dismiss or reveal drag looks like at one moment.</summary>
/// <param name="Distance">Dip dragged the way the feature goes (never negative).</param>
/// <param name="Fraction">How far through the dragged view's size that is, 0 to 1.</param>
/// <param name="ReachedThreshold">Whether letting go now would commit it (by distance; a flick can also commit).</param>
public readonly record struct DragProgressEventArgs(DragKind Kind, double Distance, double Fraction, bool ReachedThreshold);

/// <summary>Last of every dismiss or reveal drag: whether it committed or sprang back.</summary>
public readonly record struct DragEndedEventArgs(DragKind Kind, bool Committed);

/// <summary>A vertical drag no feature of the area claimed, handed to the screen: where the finger is (X, Y), the speed along Y at release, and whether the platform cancelled it.</summary>
public readonly record struct DragPoint(double X, double Y, double Velocity, bool Cancelled);

/// <summary>A sideways, undecided, dismiss or reveal gesture that has finished and settled.</summary>
public readonly record struct DragFinishedEventArgs(DragAxis Axis, DragOutcome Outcome, double X, double Y);

/// <summary>
/// The one control for every swipe and drag in an app. It owns the pan on its <see cref="Source"/> view and does whichever of these the screen sets up:
/// <list type="bullet">
/// <item><b>Skip</b> (sideways): the views marked <c>DragArea.Follows</c> follow the finger, a glyph shows at the edge they leave, a commit slides them out, runs <see cref="NextCommand"/> or <see cref="PreviousCommand"/>, waits for <see cref="ContentKey"/> to change and slides the new content in.</item>
/// <item><b>Dismiss</b> (<see cref="DismissInstead"/>, <see cref="DismissTarget"/>, <see cref="DismissDirections"/>): the target follows the finger and, far or fast enough, slides off and <see cref="DismissCommand"/> runs. Put the area on a sheet's handle for a drag-down-to-close.</item>
/// <item><b>Reveal</b> (<see cref="CanReveal"/>, <see cref="RevealDirection"/>, <see cref="RevealSurface"/>): a hidden view is dragged in under the finger (a bottom sheet pulled up, a panel from the edge) and, far or fast enough, <see cref="RevealCommand"/> runs and it rises into place. Leave the surface out when the screen moves things itself (a page opened under the finger) and follow <see cref="DragChanged"/>.</item>
/// <item><b>Anything else</b>: a vertical drag nobody claimed goes to the screen as <see cref="VerticalMoved"/> and <see cref="VerticalReleased"/> (the player page moves its own root with them).</item>
/// </list>
/// The area itself takes no touches (the chip is a transparent overlay); place it as a sibling of the source, or inside it.
/// <para>It holds the views it was given and subscribes to nothing but its own pan, which leaves with <c>Unloaded</c>, so it needs no disposal; call <see cref="Reset"/> when the screen opens or the views are taken over.</para>
/// <code>&lt;tk:DragArea Source="{x:Reference Card}" NextCommand="{Binding NextCommand}" PreviousCommand="{Binding PreviousCommand}" /&gt;</code>
/// </summary>
/// <remarks>Colours come from the PrimaryContainer and OnPrimaryContainer <see cref="ThemeColors"/> tokens.</remarks>
public sealed partial class DragArea : ContentView, ISwipeRouted
{
    /// <summary>The view the pan sits on; its width is the skip's extent.</summary>
    public static readonly BindableProperty SourceProperty = BindableProperty.Create(nameof(Source), typeof(View), typeof(DragArea), null, propertyChanged: (b, o, n) => ((DragArea)b).OnSourceChanged((View?)o, (View?)n));

    /// <summary>The view whose sideways drags skip, followed from raw touches (Android, Windows) so a scrolling list inside it cannot swallow them.</summary>
    public static readonly BindableProperty RoutedZoneProperty = BindableProperty.Create(nameof(RoutedZone), typeof(View), typeof(DragArea), null, propertyChanged: (b, o, n) => ((DragArea)b).OnRoutedZoneChanged());

    /// <summary>False while the area should do nothing (a sheet that is not open).</summary>
    public static readonly BindableProperty IsDragEnabledProperty = BindableProperty.Create(nameof(IsDragEnabled), typeof(bool), typeof(DragArea), true);

    /// <summary>False while sideways drags should not skip (live radio): dismiss and reveal still work.</summary>
    public static readonly BindableProperty IsSkipEnabledProperty = BindableProperty.Create(nameof(IsSkipEnabled), typeof(bool), typeof(DragArea), true);

    public static readonly BindableProperty CanSwipeNextProperty = BindableProperty.Create(nameof(CanSwipeNext), typeof(bool), typeof(DragArea), false);
    public static readonly BindableProperty CanSwipePreviousProperty = BindableProperty.Create(nameof(CanSwipePrevious), typeof(bool), typeof(DragArea), false);
    public static readonly BindableProperty NextCommandProperty = BindableProperty.Create(nameof(NextCommand), typeof(ICommand), typeof(DragArea), null);
    public static readonly BindableProperty PreviousCommandProperty = BindableProperty.Create(nameof(PreviousCommand), typeof(ICommand), typeof(DragArea), null);

    /// <summary>Identifies the content shown (a song key): after a skip the new content slides in once this changes, or after a timeout.</summary>
    public static readonly BindableProperty ContentKeyProperty = BindableProperty.Create(nameof(ContentKey), typeof(string), typeof(DragArea), null);

    public static readonly BindableProperty NextGlyphProperty = BindableProperty.Create(nameof(NextGlyph), typeof(string), typeof(DragArea), "");
    public static readonly BindableProperty PreviousGlyphProperty = BindableProperty.Create(nameof(PreviousGlyph), typeof(string), typeof(DragArea), "");

    /// <summary>A round chip behind the glyph; off for the glyph alone.</summary>
    public static readonly BindableProperty FilledProperty = BindableProperty.Create(nameof(Filled), typeof(bool), typeof(DragArea), true, propertyChanged: (b, _, _) => ((DragArea)b).ApplyStyle());

    /// <summary>When on, a drag in <see cref="DismissDirections"/> moves <see cref="DismissTarget"/> away and runs <see cref="DismissCommand"/> instead of skipping.</summary>
    public static readonly BindableProperty DismissInsteadProperty = BindableProperty.Create(nameof(DismissInstead), typeof(bool), typeof(DragArea), false);

    public static readonly BindableProperty DismissTargetProperty = BindableProperty.Create(nameof(DismissTarget), typeof(View), typeof(DragArea), null);
    public static readonly BindableProperty DismissCommandProperty = BindableProperty.Create(nameof(DismissCommand), typeof(ICommand), typeof(DragArea), null);
    public static readonly BindableProperty DismissDirectionsProperty = BindableProperty.Create(nameof(DismissDirections), typeof(DragDirection), typeof(DragArea), DragDirection.Horizontal);

    /// <summary>True while a drag may pull <see cref="RevealSurface"/> in (false once it is open).</summary>
    public static readonly BindableProperty CanRevealProperty = BindableProperty.Create(nameof(CanReveal), typeof(bool), typeof(DragArea), false);

    /// <summary>The way the finger moves to pull the hidden view in.</summary>
    public static readonly BindableProperty RevealDirectionProperty = BindableProperty.Create(nameof(RevealDirection), typeof(DragDirection), typeof(DragArea), DragDirection.Up);

    /// <summary>The view that appears: made visible when a reveal starts and hidden again when it is let go too early. Null when the screen handles that itself.</summary>
    public static readonly BindableProperty RevealHostProperty = BindableProperty.Create(nameof(RevealHost), typeof(View), typeof(DragArea), null);

    /// <summary>The view that moves; it may be the host itself or a child of it. Null when the screen moves things itself.</summary>
    public static readonly BindableProperty RevealSurfaceProperty = BindableProperty.Create(nameof(RevealSurface), typeof(View), typeof(DragArea), null);

    /// <summary>The length (dip) the reveal travels; 0 measures the host (or surface) along the drag. Set it when that is not measured yet or the view is smaller than its host.</summary>
    public static readonly BindableProperty RevealExtentProperty = BindableProperty.Create(nameof(RevealExtent), typeof(double), typeof(DragArea), 0d);

    public static readonly BindableProperty RevealCommandProperty = BindableProperty.Create(nameof(RevealCommand), typeof(ICommand), typeof(DragArea), null);

    /// <summary>Marks a view inside <see cref="Source"/> that follows the finger and slides out and in with a skip.</summary>
    public static readonly BindableProperty FollowsProperty = BindableProperty.CreateAttached("Follows", typeof(bool), typeof(DragArea), false);

    public static bool GetFollows(BindableObject view) => (bool)view.GetValue(FollowsProperty);

    public static void SetFollows(BindableObject view, bool value) => view.SetValue(FollowsProperty, value);

    private const double SkipLeaveShare = 0.35;
    private const double SkipEnterShare = 0.25;
    private const uint SlideOutMilliseconds = 120;
    private const uint SlideInMilliseconds = 220;
    private const uint SnapBackMilliseconds = 180;
    private const int ContentChangeTimeoutMilliseconds = 700;

    private readonly PanGestureRecognizer _pan = new();
    private readonly Border _chip = new() { StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 24 } };
    private readonly Label _glyph = new() { FontFamily = "MaterialIcons", FontSize = 26, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
    private DragRules? _rules;
    private DragRules? _revealRules;
    private DragGesture? _gesture;
    private List<VisualElement>? _targets;
    private bool _ignoring;
    private bool _lockRaised;
    private bool _skipping;
    private int _version;
    private bool _dismissing;
    private double _dismissDistance;
    private bool _routed;
    private int _routeId;
    private View? _zone;
    private bool _revealing;
    private bool _revealCommitted;
    private double _revealDistance;

    public DragArea()
    {
        _chip.Content = _glyph;
        Content = _chip;
        IsVisible = false;
        InputTransparent = true;
        Opacity = 0;
        VerticalOptions = LayoutOptions.Center;
        ThemeColors.Set(_glyph, Label.TextColorProperty, "OnPrimaryContainer");
        ApplyStyle();
        _pan.PanUpdated += OnPanUpdated;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>A pan has begun; set Cancel to ignore this gesture.</summary>
    public event EventHandler<DragGestureStartingEventArgs>? Starting;

    /// <summary>An accepted gesture has begun (animations of the moved views are already cancelled).</summary>
    public event EventHandler? Started;

    /// <summary>The gesture's direction has been decided; it stays that way until the finger lifts.</summary>
    public event EventHandler<DragAxis>? AxisLocked;

    /// <summary>A dismiss or reveal drag counts (the finger has gone far enough along it).</summary>
    public event EventHandler<DragKind>? DragStarted;

    /// <summary>The finger moved a dismiss or reveal drag and the views are already where they belong; use it for a fade or to move something yourself.</summary>
    public event EventHandler<DragProgressEventArgs>? DragChanged;

    /// <summary>Released far or fast enough: a dismiss has slid out of sight (hide it for real here); a reveal is about to rise into place (open it for real here); a skip is about to start.</summary>
    public event EventHandler<DragKind>? DragCommitted;

    /// <summary>Released too soon: the views have sprung back (a reveal has sunk away).</summary>
    public event EventHandler<DragKind>? DragSettled;

    /// <summary>Last of every dismiss or reveal drag that was not interrupted.</summary>
    public event EventHandler<DragEndedEventArgs>? DragEnded;

    /// <summary>The finger moves along a vertical drag no feature claimed.</summary>
    public event EventHandler<DragPoint>? VerticalMoved;

    /// <summary>An unclaimed vertical drag ended (or the platform cancelled it).</summary>
    public event EventHandler<DragPoint>? VerticalReleased;

    /// <summary>A gesture ended and everything has settled: how it went.</summary>
    public event EventHandler<DragFinishedEventArgs>? Finished;

    public View? Source
    {
        get => (View?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public View? RoutedZone
    {
        get => (View?)GetValue(RoutedZoneProperty);
        set => SetValue(RoutedZoneProperty, value);
    }

    public bool IsDragEnabled
    {
        get => (bool)GetValue(IsDragEnabledProperty);
        set => SetValue(IsDragEnabledProperty, value);
    }

    public bool IsSkipEnabled
    {
        get => (bool)GetValue(IsSkipEnabledProperty);
        set => SetValue(IsSkipEnabledProperty, value);
    }

    public bool CanSwipeNext
    {
        get => (bool)GetValue(CanSwipeNextProperty);
        set => SetValue(CanSwipeNextProperty, value);
    }

    public bool CanSwipePrevious
    {
        get => (bool)GetValue(CanSwipePreviousProperty);
        set => SetValue(CanSwipePreviousProperty, value);
    }

    public ICommand? NextCommand
    {
        get => (ICommand?)GetValue(NextCommandProperty);
        set => SetValue(NextCommandProperty, value);
    }

    public ICommand? PreviousCommand
    {
        get => (ICommand?)GetValue(PreviousCommandProperty);
        set => SetValue(PreviousCommandProperty, value);
    }

    public string? ContentKey
    {
        get => (string?)GetValue(ContentKeyProperty);
        set => SetValue(ContentKeyProperty, value);
    }

    public string NextGlyph
    {
        get => (string)GetValue(NextGlyphProperty);
        set => SetValue(NextGlyphProperty, value);
    }

    public string PreviousGlyph
    {
        get => (string)GetValue(PreviousGlyphProperty);
        set => SetValue(PreviousGlyphProperty, value);
    }

    public bool Filled
    {
        get => (bool)GetValue(FilledProperty);
        set => SetValue(FilledProperty, value);
    }

    public bool DismissInstead
    {
        get => (bool)GetValue(DismissInsteadProperty);
        set => SetValue(DismissInsteadProperty, value);
    }

    public View? DismissTarget
    {
        get => (View?)GetValue(DismissTargetProperty);
        set => SetValue(DismissTargetProperty, value);
    }

    public ICommand? DismissCommand
    {
        get => (ICommand?)GetValue(DismissCommandProperty);
        set => SetValue(DismissCommandProperty, value);
    }

    /// <summary>The ways a drag dismisses (default: both ways sideways; a bottom sheet leaves <c>Down</c>); a drag the other way leaves the target where it is.</summary>
    public DragDirection DismissDirections
    {
        get => (DragDirection)GetValue(DismissDirectionsProperty);
        set => SetValue(DismissDirectionsProperty, value);
    }

    public bool CanReveal
    {
        get => (bool)GetValue(CanRevealProperty);
        set => SetValue(CanRevealProperty, value);
    }

    public DragDirection RevealDirection
    {
        get => (DragDirection)GetValue(RevealDirectionProperty);
        set => SetValue(RevealDirectionProperty, value);
    }

    public View? RevealHost
    {
        get => (View?)GetValue(RevealHostProperty);
        set => SetValue(RevealHostProperty, value);
    }

    public View? RevealSurface
    {
        get => (View?)GetValue(RevealSurfaceProperty);
        set => SetValue(RevealSurfaceProperty, value);
    }

    public double RevealExtent
    {
        get => (double)GetValue(RevealExtentProperty);
        set => SetValue(RevealExtentProperty, value);
    }

    public ICommand? RevealCommand
    {
        get => (ICommand?)GetValue(RevealCommandProperty);
        set => SetValue(RevealCommandProperty, value);
    }

    /// <summary>How far (dip) a drag must go before its direction is decided; a handle that should start at once sets 1.</summary>
    public double AxisLockDistance { get; set; } = DragRules.Default.AxisLockDistance;

    /// <summary>Share of the dragged view's size past which a skip or dismiss commits.</summary>
    public double CommitShare { get; set; } = DragRules.Default.CommitShare;

    public double MinimumCommitDistance { get; set; } = DragRules.Default.MinimumCommitDistance;

    /// <summary>A flick at least this fast (dip per second) commits from a short distance.</summary>
    public double FlickVelocity { get; set; } = DragRules.Default.FlickVelocity;

    public double MinimumFlickDistance { get; set; } = DragRules.Default.MinimumFlickDistance;

    /// <summary>The dragged view follows the finger at this share of the distance (1 for a sheet that sticks to it).</summary>
    public double FollowRatio { get; set; } = DragRules.Default.FollowRatio;

    /// <summary>How much a dismissed view fades as the drag nears its commit point (0 for none).</summary>
    public double DragFade { get; set; } = 0.4;

    /// <summary>Share of the reveal's length a release must pass to open it.</summary>
    public double RevealShare { get; set; } = 0.22;

    public double RevealMinimumDistance { get; set; } = 80;

    /// <summary>Longest time (ms) for a reveal to rise into place.</summary>
    public uint RevealOpenDuration { get; set; } = 220;

    /// <summary>Longest time (ms) for a dismissed view to slide away or a reveal to sink back.</summary>
    public uint SlideAwayDuration { get; set; } = 200;

    /// <summary>True from the first move of a reveal until it has settled, however the finger left: the screen's own show animation must not run meanwhile, the drag already did it.</summary>
    public bool IsRevealActive { get; private set; }

    /// <summary>The hold/release of a drawn-once layer, for a page that moves its own big view (Android only).</summary>
    public static void HoldLayer(VisualElement view)
    {
#if ANDROID
        if (view.Handler?.PlatformView is Android.Views.View native)
            native.SetLayerType(Android.Views.LayerType.Hardware, null);
#endif
    }

    public static void ReleaseLayer(VisualElement view)
    {
#if ANDROID
        if (view.Handler?.PlatformView is Android.Views.View native)
            native.SetLayerType(Android.Views.LayerType.None, null);
#endif
    }

    /// <summary>Everything the drag moved glides back. False when motion is reduced and nothing was animated: the caller resets.</summary>
    public static async Task<bool> RestAsync(IReadOnlyList<VisualElement> targets)
    {
        if (Motion.Reduced)
            return false;

        await Task.WhenAll(targets.SelectMany(target => new[] { target.TranslateToAsync(0, 0, SnapBackMilliseconds, Easing.CubicOut), target.FadeToAsync(1, SnapBackMilliseconds) }).ToArray());
        return true;
    }

    /// <summary>Stops everything and puts the moved views back at once; also call it when the screen opens. A reveal in progress is dropped without an event (its host stays as it is).</summary>
    public void Reset()
    {
        var all = AllTargets();
        foreach (var target in all)
        {
            target.CancelAnimations();
            target.TranslationX = 0;
            target.TranslationY = 0;
            target.Opacity = 1;
        }

        InterruptReveal();
        _version++;
        _dismissing = false;
        this.CancelAnimations();
        Hide();
    }

    /// <summary>The screen takes the reveal's views over (it is hidden by other means): stops it and puts the surface at rest without an event. Does not hide the host.</summary>
    public void InterruptReveal()
    {
        _version++;
        _revealing = false;
        if (!IsRevealActive)
            return;

        IsRevealActive = false;
        if (RevealSurface is { } surface)
        {
            surface.CancelAnimations();
            surface.TranslationX = 0;
            surface.TranslationY = 0;
            ReleaseLayer(surface);
        }
    }

    /// <summary>One light tick as a drag the screen handles itself (a vertical one) reaches its point of no return.</summary>
    public void TickWhenCrossed(bool reached)
    {
        if (Gesture.Cross(reached))
            Haptics.Click();
    }

    /// <summary>Re-arms the tick for a drag that is not this pan (a sheet moved by another area).</summary>
    public void ResetTick() => Gesture.ResetCross();

    private DragRules Rules => _rules ??= new(AxisLockDistance, DragRules.Default.AxisDominance, MinimumFlickDistance, FlickVelocity, FollowRatio, DragRules.Default.ResistanceRatio, DragRules.Default.ResistanceLimit, CommitShare, MinimumCommitDistance);

    private DragRules RevealRules => _revealRules ??= Rules with { CommitShare = RevealShare, MinimumCommitDistance = RevealMinimumDistance };

    // The rules are read when the first gesture starts; set the numbers in the XAML.
    private DragGesture Gesture => _gesture ??= new(Rules);

    private void OnLoaded(object? sender, EventArgs e)
    {
        _targets = null;
        if (Source is { } source && !source.GestureRecognizers.Contains(_pan))
            source.GestureRecognizers.Add(_pan);

        AttachRouter();
    }

    private void OnRoutedZoneChanged()
    {
        if (IsLoaded)
            AttachRouter();
    }

    // The zone's native view may appear after Loaded, so it is registered again when its handler changes.
    private void AttachRouter()
    {
        DetachRouter();
#if ANDROID || WINDOWS
        if (RoutedZone is not { } zone)
            return;

        _zone = zone;
        zone.HandlerChanged += OnZoneHandlerChanged;
        RegisterRouter();
#endif
    }

    private void DetachRouter()
    {
        if (_zone is not null)
            _zone.HandlerChanged -= OnZoneHandlerChanged;

        _zone = null;
#if ANDROID
        MyToolkit.Platforms.Android.SegmentSwipeRouter.Unregister(this);
#elif WINDOWS
        MyToolkit.Platforms.Windows.SwipePointerRouter.Unregister(this);
#endif
    }

    private void OnZoneHandlerChanged(object? sender, EventArgs e)
    {
#if ANDROID
        MyToolkit.Platforms.Android.SegmentSwipeRouter.Unregister(this);
#elif WINDOWS
        MyToolkit.Platforms.Windows.SwipePointerRouter.Unregister(this);
#endif
        RegisterRouter();
    }

    private void RegisterRouter()
    {
#if ANDROID
        MyToolkit.Platforms.Android.SegmentSwipeRouter.Register(this);
#elif WINDOWS
        MyToolkit.Platforms.Windows.SwipePointerRouter.Register(this);
#endif
    }

    private void OnUnloaded(object? sender, EventArgs e)
    {
        Source?.GestureRecognizers.Remove(_pan);
        DetachRouter();
        _routed = false;
    }

    View? ISwipeRouted.SwipeZone => RoutedZone;

    // The router follows the finger itself from here: the pan on the source is ignored until the drag ends.
    bool ISwipeRouted.TryBeginDrag()
    {
        if (_skipping || !SkipClaims || !IsDragEnabled)
            return false;

        Gesture.Update(PanPhase.Started, 0, 0, Stopwatch.GetTimestamp());
        Begin(routed: true);
        if (_ignoring)
            return false;

        _routed = true;
        _routeId++;
        return true;
    }

    void ISwipeRouted.DragTo(double dx)
    {
        Gesture.Update(PanPhase.Running, dx, 0, Stopwatch.GetTimestamp());
        Move();
    }

    void ISwipeRouted.EndDrag(double dx) => _ = EndRoutedAsync(dx);

    private async Task EndRoutedAsync(double dx)
    {
        var id = _routeId;
        try
        {
            var cancelled = dx == 0;
            Gesture.Update(cancelled ? PanPhase.Canceled : PanPhase.Completed, dx, 0, Stopwatch.GetTimestamp());
            await EndAsync(cancelled);
        }
        catch (Exception ex)
        {
            ServiceHelper.GetSafe<AppLogger>()?.LogErrorEvent("ui.drag_failed", ex);
        }
        finally
        {
            // A newer drag may have started meanwhile; it owns the flag now.
            if (id == _routeId)
                _routed = false;
        }
    }

    private void OnSourceChanged(View? old, View? source)
    {
        old?.GestureRecognizers.Remove(_pan);
        _targets = null;
        if (source is not null && IsLoaded && !source.GestureRecognizers.Contains(_pan))
            source.GestureRecognizers.Add(_pan);
    }

    // A throwing command or handler would otherwise end the process from async void.
    private async void OnPanUpdated(object? sender, PanUpdatedEventArgs e)
    {
        try
        {
            await PanAsync(e);
        }
        catch (Exception ex)
        {
            ServiceHelper.GetSafe<AppLogger>()?.LogErrorEvent("ui.drag_failed", ex);
        }
    }

    private async Task PanAsync(PanUpdatedEventArgs e)
    {
        // A skip is sliding the content out and in: nothing new starts until it is done. A routed drag is followed by the router.
        if (_skipping || _routed)
            return;

        var gesture = Gesture;
        var phase = e.StatusType switch
        {
            GestureStatus.Started => PanPhase.Started,
            GestureStatus.Running => PanPhase.Running,
            GestureStatus.Completed => PanPhase.Completed,
            _ => PanPhase.Canceled,
        };

        switch (gesture.Update(phase, e.TotalX, e.TotalY, Stopwatch.GetTimestamp()))
        {
            case DragStep.Started:
                Begin();
                break;

            case DragStep.Moved:
                if (!_ignoring)
                    Move();

                break;

            case DragStep.Released:
                if (!_ignoring)
                    await EndAsync(false);

                break;

            default:
                if (!_ignoring)
                    await EndAsync(true);

                break;
        }
    }

    private void Begin(bool routed = false)
    {
        var starting = new DragGestureStartingEventArgs { IsRouted = routed };
        Starting?.Invoke(this, starting);
        _ignoring = !IsDragEnabled || starting.Cancel;
        if (_ignoring)
            return;

        _lockRaised = false;
        _dismissing = false;

        // A reveal still settling from the last drag ends at once: this drag starts from a clean state.
        if (IsRevealActive)
        {
            RevealSurface?.CancelAnimations();
            _revealing = false;
            FinishReveal(_revealCommitted);
        }

        _version++;
        foreach (var target in AllTargets())
            target.CancelAnimations();

        this.CancelAnimations();
        Started?.Invoke(this, EventArgs.Empty);
    }

    // ── what a move means ─────────────────────────────────────────────

    // Where a router exists, a sideways skip comes from it alone; the pan keeps the vertical drags.
#if ANDROID || WINDOWS
    private bool RoutesSkip => RoutedZone is not null;
#else
    private bool RoutesSkip => false;
#endif

    private bool SkipClaims => IsSkipEnabled && (NextCommand is not null || PreviousCommand is not null);

    private bool DismissClaims(DragAxis axis) => DismissInstead && DismissTarget is not null && (DismissDirections & (axis == DragAxis.Vertical ? DragDirection.Vertical : DragDirection.Horizontal)) != 0;

    private static DragAxis AxisOf(DragDirection direction) => DragRules.IsVertical(direction) ? DragAxis.Vertical : DragAxis.Horizontal;

    private void Move()
    {
        var gesture = Gesture;
        var axis = gesture.Axis;
        if (!_lockRaised && axis != DragAxis.Undecided)
        {
            _lockRaised = true;
            AxisLocked?.Invoke(this, axis);
        }

        if (axis == DragAxis.Undecided)
            return;

        // Dragged the way a reveal goes: that is the reveal's. Turned back the other way, it goes at once and the drag is the screen's.
        if (CanReveal && AxisOf(RevealDirection) == axis)
        {
            var along = DragRules.Along(RevealDirection, gesture.X, gesture.Y);
            if (along < 0 && _revealing)
                CancelRevealNow();

            if (along > 0 || _revealing)
            {
                FollowReveal(Math.Max(0, along));
                if (along > 0)
                    return;
            }
        }

        if (DismissClaims(axis))
        {
            FollowDismiss(axis, gesture.X, gesture.Y);
            return;
        }

        if (axis == DragAxis.Horizontal)
        {
            if (SkipClaims && (!RoutesSkip || _routed))
                FollowSkip(gesture.X);

            return;
        }

        VerticalMoved?.Invoke(this, new DragPoint(gesture.X, gesture.Y, 0, false));
    }

    private async Task EndAsync(bool cancelled)
    {
        var gesture = Gesture;
        var axis = gesture.Axis;
        var release = cancelled ? new DragRelease(gesture.X, gesture.Y, 0, 0) : gesture.Release;
        var outcome = DragOutcome.Ignored;
        var claimed = false;

        if (_revealing)
        {
            var along = DragRules.Along(RevealDirection, release.X, release.Y);
            var velocity = DragRules.Along(RevealDirection, release.VelocityX, release.VelocityY);
            var open = !cancelled && RevealRules.Commits(Math.Max(_revealDistance, along), velocity, RevealLength());
            claimed = along > 0 || open;
            var distance = Math.Max(_revealDistance, along);
            await SettleRevealAsync(open, distance, velocity);
            outcome = open ? DragOutcome.Revealed : DragOutcome.Cancelled;
        }

        if (_dismissing)
        {
            claimed = true;
            outcome = await FinishDismissAsync(axis, release, cancelled);
        }

        if (claimed)
        {
            Finished?.Invoke(this, new DragFinishedEventArgs(axis, outcome, release.X, release.Y));
            return;
        }

        if (axis == DragAxis.Vertical)
        {
            VerticalReleased?.Invoke(this, new DragPoint(release.X, release.Y, release.VelocityY, cancelled));
            if (cancelled)
                await RestSkipAsync();

            return;
        }

        if (cancelled)
        {
            await RestSkipAsync();
            return;
        }

        if (axis == DragAxis.Horizontal && SkipClaims && (!RoutesSkip || _routed))
            outcome = await FinishSkipAsync(release);
        else
            await RestSkipAsync();

        Finished?.Invoke(this, new DragFinishedEventArgs(axis, outcome, release.X, release.Y));
    }

    // ── shared ────────────────────────────────────────────────────────

    private static void Run(ICommand? command)
    {
        if (command is not null && command.CanExecute(null))
            command.Execute(null);
    }

    // The views marked Follows inside the source, found once and again after the source changes.
    private List<VisualElement> Targets()
    {
        if (_targets is not null)
            return _targets;

        _targets = [];
        if (Source is IVisualTreeElement root)
            Collect(root, _targets);

        return _targets;
    }

    private List<VisualElement> AllTargets()
    {
        var all = new List<VisualElement>(Targets());
        if (DismissTarget is { } target && !all.Contains(target))
            all.Add(target);

        return all;
    }

    private static void Collect(IVisualTreeElement parent, List<VisualElement> into)
    {
        foreach (var child in parent.GetVisualChildren())
        {
            if (child is VisualElement view && GetFollows(view))
                into.Add(view);
            else
                Collect(child, into);
        }
    }

    private void Hide() => IsVisible = false;

    private void ApplyStyle()
    {
        if (Filled)
        {
            ThemeColors.Set(_chip, BackgroundColorProperty, "PrimaryContainer");
            _chip.WidthRequest = 48;
            _chip.HeightRequest = 48;
            return;
        }

        _chip.StrokeShape = new Microsoft.Maui.Controls.Shapes.Rectangle();
        _chip.SetAppThemeColor(BackgroundColorProperty, Colors.Transparent, Colors.Transparent);
        _chip.WidthRequest = -1;
        _chip.HeightRequest = -1;
    }
}
