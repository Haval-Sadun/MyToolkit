using MyToolkit.Logging;
using MyToolkit.Services;
using MyToolkit.Theme;

namespace MyToolkit.Controls;

/// <summary>A master list with an inline detail pane from the breakpoint (its own back stack, a root view, drill-downs pushed in), and the master alone below it, where taps push pages as usual.</summary>
/// <remarks>Fill <see cref="Master"/> and <see cref="RootTemplate"/>, bind <see cref="IsWide"/> if the master needs it, call <see cref="TryHandleBack"/> from the page's OnBackButtonPressed. It registers its pane with <see cref="InlinePanes"/> while on screen; open items through <see cref="PaneNavigator{TKey}"/> or <c>InlinePanes.OpenAsync</c>.</remarks>
[ContentProperty(nameof(Master))]
public sealed class AdaptiveMasterDetailView : ContentView
{
    /// <summary>The list side: all the page shows when narrow.</summary>
    public static readonly BindableProperty MasterProperty = BindableProperty.Create(nameof(Master), typeof(View), typeof(AdaptiveMasterDetailView), null, propertyChanged: (b, _, v) => ((AdaptiveMasterDetailView)b)._pane.Master = (View?)v);

    /// <summary>What the detail pane shows first when wide: built anew each time it is on screen.</summary>
    public static readonly BindableProperty RootTemplateProperty = BindableProperty.Create(nameof(RootTemplate), typeof(DataTemplate), typeof(AdaptiveMasterDetailView));

    /// <summary>The title over the root screen.</summary>
    public static readonly BindableProperty RootTitleProperty = BindableProperty.Create(nameof(RootTitle), typeof(string), typeof(AdaptiveMasterDetailView), string.Empty);

    /// <summary>The width, in dip, from which the detail sits beside the master.</summary>
    public static readonly BindableProperty WideFromProperty = BindableProperty.Create(nameof(WideFrom), typeof(double), typeof(AdaptiveMasterDetailView), Breakpoints.Wide, propertyChanged: (b, _, v) => ((AdaptiveMasterDetailView)b)._pane.WideFrom = (double)v);

    /// <summary>How wide a scrolling detail screen may grow.</summary>
    public static readonly BindableProperty DetailMaxWidthProperty = BindableProperty.Create(nameof(DetailMaxWidth), typeof(double), typeof(AdaptiveMasterDetailView), 760d, propertyChanged: (b, _, v) => ((AdaptiveMasterDetailView)b)._pane.DetailMaxWidth = (double)v);

    /// <summary>The master share of the width when wide, kept between <see cref="MasterMinWidth"/> and <see cref="MasterMaxWidth"/>.</summary>
    public static readonly BindableProperty MasterShareProperty = BindableProperty.Create(nameof(MasterShare), typeof(double), typeof(AdaptiveMasterDetailView), 0.25, propertyChanged: (b, _, v) => ((AdaptiveMasterDetailView)b)._pane.MasterShare = (double)v);

    public static readonly BindableProperty MasterMinWidthProperty = BindableProperty.Create(nameof(MasterMinWidth), typeof(double), typeof(AdaptiveMasterDetailView), 300d, propertyChanged: (b, _, v) => ((AdaptiveMasterDetailView)b)._pane.MasterMinWidth = (double)v);

    public static readonly BindableProperty MasterMaxWidthProperty = BindableProperty.Create(nameof(MasterMaxWidth), typeof(double), typeof(AdaptiveMasterDetailView), 380d, propertyChanged: (b, _, v) => ((AdaptiveMasterDetailView)b)._pane.MasterMaxWidth = (double)v);

    /// <summary>True while the detail is beside the master. Set by this control from its width; bind it two-way to a view-model flag.</summary>
    public static readonly BindableProperty IsWideProperty = BindableProperty.Create(nameof(IsWide), typeof(bool), typeof(AdaptiveMasterDetailView), false, BindingMode.TwoWay);

    private readonly MasterDetailView _pane = new();
    private InlinePanes? _panes;
    private bool? _wasWide;

    public AdaptiveMasterDetailView()
    {
        // The property-changed hook does not run for this control's default.
        _pane.WideFrom = WideFrom;
        _pane.SetBinding(MasterDetailView.IsWideProperty, new Binding(nameof(IsWide), BindingMode.TwoWay, source: this));
        Content = _pane;
    }

    public View? Master
    {
        get => (View?)GetValue(MasterProperty);
        set => SetValue(MasterProperty, value);
    }

    public DataTemplate? RootTemplate
    {
        get => (DataTemplate?)GetValue(RootTemplateProperty);
        set => SetValue(RootTemplateProperty, value);
    }

    public string RootTitle
    {
        get => (string)GetValue(RootTitleProperty);
        set => SetValue(RootTitleProperty, value);
    }

    public double WideFrom
    {
        get => (double)GetValue(WideFromProperty);
        set => SetValue(WideFromProperty, value);
    }

    public double DetailMaxWidth
    {
        get => (double)GetValue(DetailMaxWidthProperty);
        set => SetValue(DetailMaxWidthProperty, value);
    }

    public double MasterShare
    {
        get => (double)GetValue(MasterShareProperty);
        set => SetValue(MasterShareProperty, value);
    }

    public double MasterMinWidth
    {
        get => (double)GetValue(MasterMinWidthProperty);
        set => SetValue(MasterMinWidthProperty, value);
    }

    public double MasterMaxWidth
    {
        get => (double)GetValue(MasterMaxWidthProperty);
        set => SetValue(MasterMaxWidthProperty, value);
    }

    public bool IsWide
    {
        get => (bool)GetValue(IsWideProperty);
        set => SetValue(IsWideProperty, value);
    }

    /// <summary>Wide: closes the top detail screen and reports true. Return it, or the base call, from the page's OnBackButtonPressed.</summary>
    public bool TryHandleBack() => _wasWide == true && _pane.Pop();

    /// <summary>The page left the screen: the open detail screens stop following their data.</summary>
    public void Suspend() => _panes?.Suspend(_pane);

    /// <summary>The page is back: the screen on top follows its data again.</summary>
    public void Resume() => _panes?.Resume(_pane);

    // The pane is known to InlinePanes only while this view is on screen.
    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);

        if (args.NewHandler is null)
        {
            _panes?.Detach(_pane);
            return;
        }

        _panes = ServiceHelper.GetSafe<InlinePanes>();
        _panes?.Attach(_pane);

        // The pane empties itself when its handler goes (a tab switch); back on screen the root has to return.
        EnsureRoot();
    }

    private void EnsureRoot()
    {
        if (_wasWide == true && _pane.Depth == 0 && RootTemplate is { } template)
            _pane.ShowRoot(InlinePanes.Root(RootTitle, template, BindingContext));
    }

    // An override, not a SizeChanged subscription: nothing to unsubscribe.
    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);

        if (width <= 0)
            return;

        var wide = width >= WideFrom;
        if (wide == _wasWide)
        {
            // Same width class, but the pane may have lost its root (handler detached and back): never leave a wide pane empty.
            EnsureRoot();
            return;
        }

        _wasWide = wide;
        CrashTrail.Default.Mark("layout", $"wide={wide} width={width:0}");

        // Narrow: the pane clears itself. Wide: start on the root.
        if (wide && RootTemplate is { } template)
            _pane.ShowRoot(InlinePanes.Root(RootTitle, template, BindingContext));
    }
}
