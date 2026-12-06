using System.Windows.Input;
using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Theme;

namespace MyToolkit.Gestures;

/// <summary>Owns a sideways swipe on its <see cref="Source"/> view: the views marked <c>SwipeArea.Follows</c> follow the finger, a skip glyph shows at the edge they leave, and a commit slides them out, runs <see cref="NextCommand"/> or <see cref="PreviousCommand"/>, waits for <see cref="ContentKey"/> to change and slides the new content in. A vertical drag is handed to the screen as events.</summary>
/// <remarks>Colours come from the PrimaryContainer and OnPrimaryContainer <see cref="ThemeColors"/> tokens. Rules are <see cref="SwipeRules.Default"/>. While <see cref="DismissInstead"/> is on, <see cref="DismissTarget"/> follows alone (no hint) and a commit slides it off and runs <see cref="DismissCommand"/>.</remarks>
public partial class SwipeArea : ContentView
{
    /// <summary>The view the pan sits on; its width is the swipe's extent.</summary>
    public static readonly BindableProperty SourceProperty = BindableProperty.Create(nameof(Source), typeof(View), typeof(SwipeArea), null, propertyChanged: (b, o, n) => ((SwipeArea)b).OnSourceChanged((View?)o, (View?)n));

    public static readonly BindableProperty IsSwipeEnabledProperty = BindableProperty.Create(nameof(IsSwipeEnabled), typeof(bool), typeof(SwipeArea), true);

    public static readonly BindableProperty CanSwipeNextProperty = BindableProperty.Create(nameof(CanSwipeNext), typeof(bool), typeof(SwipeArea), false);

    public static readonly BindableProperty CanSwipePreviousProperty = BindableProperty.Create(nameof(CanSwipePrevious), typeof(bool), typeof(SwipeArea), false);

    public static readonly BindableProperty NextCommandProperty = BindableProperty.Create(nameof(NextCommand), typeof(ICommand), typeof(SwipeArea), null);

    public static readonly BindableProperty PreviousCommandProperty = BindableProperty.Create(nameof(PreviousCommand), typeof(ICommand), typeof(SwipeArea), null);

    /// <summary>Identifies the content shown (a song key): after a skip the new content slides in once this changes, or after a timeout.</summary>
    public static readonly BindableProperty ContentKeyProperty = BindableProperty.Create(nameof(ContentKey), typeof(string), typeof(SwipeArea), null);

    public static readonly BindableProperty NextGlyphProperty = BindableProperty.Create(nameof(NextGlyph), typeof(string), typeof(SwipeArea), "");

    public static readonly BindableProperty PreviousGlyphProperty = BindableProperty.Create(nameof(PreviousGlyph), typeof(string), typeof(SwipeArea), "");

    /// <summary>A round chip behind the glyph; off for the glyph alone.</summary>
    public static readonly BindableProperty FilledProperty = BindableProperty.Create(nameof(Filled), typeof(bool), typeof(SwipeArea), true, propertyChanged: (b, _, _) => ((SwipeArea)b).ApplyStyle());

    /// <summary>When on, a swipe either way moves <see cref="DismissTarget"/> off and runs <see cref="DismissCommand"/> instead of skipping.</summary>
    public static readonly BindableProperty DismissInsteadProperty = BindableProperty.Create(nameof(DismissInstead), typeof(bool), typeof(SwipeArea), false);

    public static readonly BindableProperty DismissTargetProperty = BindableProperty.Create(nameof(DismissTarget), typeof(View), typeof(SwipeArea), null);

    public static readonly BindableProperty DismissCommandProperty = BindableProperty.Create(nameof(DismissCommand), typeof(ICommand), typeof(SwipeArea), null);

    /// <summary>Marks a view inside <see cref="Source"/> that follows the finger and slides out and in with a skip.</summary>
    public static readonly BindableProperty FollowsProperty = BindableProperty.CreateAttached("Follows", typeof(bool), typeof(SwipeArea), false);

    public static bool GetFollows(BindableObject view) => (bool)view.GetValue(FollowsProperty);

    public static void SetFollows(BindableObject view, bool value) => view.SetValue(FollowsProperty, value);

    private readonly SwipeGesture _gesture = new();
    private readonly PanGestureRecognizer _pan = new();
    private List<VisualElement>? _targets;
    private bool _ignoring;
    private bool _lockRaised;
    private bool _settling;

    public SwipeArea()
    {
        InitializeComponent();
        ThemeColors.Set(Glyph, Label.TextColorProperty, "OnPrimaryContainer");
        ApplyStyle();
        _pan.PanUpdated += OnPanUpdated;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>A pan has begun; set Cancel to ignore this gesture.</summary>
    public event EventHandler<SwipeStartingEventArgs>? Starting;

    /// <summary>An accepted gesture has begun (animations of the swiped views are already cancelled).</summary>
    public event EventHandler? Started;

    /// <summary>The gesture's direction has been decided; it stays that way until the finger lifts. Other pans on the same view should stand down.</summary>
    public event EventHandler<SwipeAxis>? AxisLocked;

    /// <summary>The finger moves along a vertical drag.</summary>
    public event EventHandler<SwipeVerticalEventArgs>? VerticalMoved;

    /// <summary>A vertical drag ended (or the platform cancelled it).</summary>
    public event EventHandler<SwipeVerticalEventArgs>? VerticalReleased;

    /// <summary>A sideways (or undecided) gesture ended and everything has settled.</summary>
    public event EventHandler<SwipeFinishedEventArgs>? Finished;

    public View? Source
    {
        get => (View?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public bool IsSwipeEnabled
    {
        get => (bool)GetValue(IsSwipeEnabledProperty);
        set => SetValue(IsSwipeEnabledProperty, value);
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

    /// <summary>Stops everything and puts the swiped views back at once; also call it when the screen opens.</summary>
    public void Reset()
    {
        var all = AllTargets();
        SwipeAnimator.Reset(all);
        this.CancelAnimations();
        Hide();
    }

    /// <summary>One light tick as a drag the screen handles itself (a vertical one) reaches its point of no return.</summary>
    public void TickWhenCrossed(bool reached) => _gesture.TickWhenCrossed(reached);

    /// <summary>Re-arms the tick for a drag that is not this pan (a sheet moved by another behaviour).</summary>
    public void ResetTick() => _gesture.ResetCross();

    private void OnLoaded(object? sender, EventArgs e)
    {
        _targets = null;
        if (Source is { } source && !source.GestureRecognizers.Contains(_pan))
            source.GestureRecognizers.Add(_pan);
    }

    private void OnUnloaded(object? sender, EventArgs e) => Source?.GestureRecognizers.Remove(_pan);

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
            await PanUpdatedAsync(e);
        }
        catch (Exception ex)
        {
            ServiceHelper.GetSafe<AppLogger>()?.LogErrorEvent("ui.swipe_failed", ex);
        }
    }

    private async Task PanUpdatedAsync(PanUpdatedEventArgs e)
    {
        if (_settling)
            return;

        var step = _gesture.Update(e);
        if (step == SwipeStep.Started)
        {
            var starting = new SwipeStartingEventArgs();
            Starting?.Invoke(this, starting);
            _ignoring = !IsSwipeEnabled || starting.Cancel;
            if (_ignoring)
                return;

            _lockRaised = false;
            SwipeAnimator.CancelAll(AllTargets());
            this.CancelAnimations();
            Started?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (_ignoring)
            return;

        switch (step)
        {
            case SwipeStep.Moved:
                Move();
                break;

            case SwipeStep.Released:
                await ReleaseAsync();
                break;

            case SwipeStep.Canceled:
                await CancelAsync();
                break;
        }
    }

    private void Move()
    {
        if (!_lockRaised && _gesture.Axis != SwipeAxis.Undecided)
        {
            _lockRaised = true;
            AxisLocked?.Invoke(this, _gesture.Axis);
        }

        if (_gesture.Axis == SwipeAxis.Horizontal)
            FollowSideways(_gesture.X);
        else if (_gesture.Axis == SwipeAxis.Vertical)
            VerticalMoved?.Invoke(this, new SwipeVerticalEventArgs(_gesture.X, _gesture.Y, 0, false));
    }

    private bool Dismisses => DismissInstead && DismissTarget is not null;

    private bool CanSwipe(double dx) => Dismisses || (dx < 0 ? CanSwipeNext : CanSwipePrevious);

    private double Extent => Math.Max(1, (Dismisses ? DismissTarget : Source)?.Width ?? 0);

    private void FollowSideways(double dx)
    {
        var canSwipe = CanSwipe(dx);
        var rules = SwipeRules.Default;
        var offset = rules.Follow(dx, canSwipe, Extent);
        var progress = canSwipe ? SwipeRules.Progress(dx, rules.CommitDistance(Extent)) : 0;

        if (Dismisses)
        {
            DismissTarget!.TranslationX = offset;
            DismissTarget.Opacity = 1 - 0.4 * progress;
        }
        else
        {
            foreach (var target in Targets())
            {
                target.TranslationX = offset;
                target.Opacity = 1 - 0.4 * progress;
            }

            ShowHint(dx < 0, progress);
        }

        _gesture.TickWhenCrossed(progress >= 1);
    }

    private async Task ReleaseAsync()
    {
        var release = _gesture.Release;
        if (_gesture.Axis == SwipeAxis.Vertical)
        {
            VerticalReleased?.Invoke(this, new SwipeVerticalEventArgs(release.X, release.Y, release.VelocityY, false));
            return;
        }

        var outcome = SwipeOutcome.Ignored;
        if (_gesture.Axis == SwipeAxis.Horizontal)
            outcome = await FinishSidewaysAsync(release);
        else
            await RestAsync();

        Finished?.Invoke(this, new SwipeFinishedEventArgs(_gesture.Axis, outcome, release.X, release.Y));
    }

    private async Task CancelAsync()
    {
        if (_gesture.Axis == SwipeAxis.Vertical)
            VerticalReleased?.Invoke(this, new SwipeVerticalEventArgs(_gesture.X, _gesture.Y, 0, true));

        await RestAsync();
    }

    private async Task<SwipeOutcome> FinishSidewaysAsync(SwipeRelease release)
    {
        var rules = SwipeRules.Default;
        var towardsNext = release.X < 0;
        var canSwipe = CanSwipe(release.X);
        var committed = rules.ShouldCommit(Math.Abs(release.X), release.VelocityAlongX, rules.CommitDistance(Extent));

        if (committed && Dismisses)
        {
            await DismissAsync(towardsNext);
            return SwipeOutcome.Dismissed;
        }

        if (committed && canSwipe)
        {
            await SkipAsync(towardsNext);
            return towardsNext ? SwipeOutcome.Next : SwipeOutcome.Previous;
        }

        await RestAsync();
        return canSwipe ? SwipeOutcome.Cancelled : SwipeOutcome.NoMore;
    }

    // The content leaves the way the finger was going, the next one comes in from the other side.
    private async Task SkipAsync(bool towardsNext)
    {
        _settling = true;
        try
        {
            Hide();
            await SwipeAnimator.SlideSwapAsync(Targets(), Extent, towardsNext, async () =>
            {
                var before = ContentKey;
                Run(towardsNext ? NextCommand : PreviousCommand);

                // The new content arrives a moment after the command: sliding in before that shows the old one again.
                await PropertyChangeWait.UntilAsync(this, nameof(ContentKey), () => ContentKey != before, SwipeAnimator.ContentChangeTimeoutMilliseconds);
            });
        }
        finally
        {
            Reset();
            _settling = false;
        }
    }

    private async Task DismissAsync(bool towardsNext)
    {
        _settling = true;
        try
        {
            Hide();
            if (!Motion.Reduced && DismissTarget is { } target)
                await SwipeAnimator.SlideOffAsync(target, Extent, towardsNext);

            Run(DismissCommand);
        }
        finally
        {
            Reset();
            _settling = false;
        }
    }

    private async Task RestAsync()
    {
        Hide();
        var all = AllTargets();
        if (!await SwipeAnimator.RestAsync(all))
            SwipeAnimator.Reset(all);
    }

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

    // The glyph sits on the edge the views are dragged away from: dragging left (towards next) it is on the right. End and Start follow the flow direction; the side is physical.
    private void ShowHint(bool towardsNext, double progress)
    {
        if (progress <= 0)
        {
            Hide();
            return;
        }

        var rightToLeft = ((IVisualElementController)this).EffectiveFlowDirection.HasFlag(EffectiveFlowDirection.RightToLeft);
        HorizontalOptions = towardsNext != rightToLeft ? LayoutOptions.End : LayoutOptions.Start;
        Glyph.Text = towardsNext ? NextGlyph : PreviousGlyph;
        IsVisible = true;
        Opacity = progress;
        Scale = 0.7 + 0.3 * progress;
    }

    private void Hide() => IsVisible = false;

    private void ApplyStyle()
    {
        if (Filled)
        {
            ThemeColors.Set(Chip, BackgroundColorProperty, "PrimaryContainer");
            Chip.WidthRequest = 48;
            Chip.HeightRequest = 48;
            return;
        }

        Chip.StrokeShape = new Microsoft.Maui.Controls.Shapes.Rectangle();
        Chip.SetAppThemeColor(BackgroundColorProperty, Colors.Transparent, Colors.Transparent);
        Chip.WidthRequest = -1;
        Chip.HeightRequest = -1;
    }
}
