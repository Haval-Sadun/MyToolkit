using System.Collections;
using MyToolkit.Logging;

namespace MyToolkit.Controls;

/// <summary>A virtualized grid of equal-width cells (the template's cell includes its right margin): as many columns as fit, the spare width shared between them.</summary>
public partial class FixedCellGridView : ContentView
{
    private const double LeftInset = 16;
    private const double RightInset = 4;

    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), typeof(FixedCellGridView), null, propertyChanged: static (b, _, v) => ((FixedCellGridView)b).Cells.ItemsSource = (IEnumerable?)v);

    public static readonly BindableProperty ItemTemplateProperty = BindableProperty.Create(nameof(ItemTemplate), typeof(DataTemplate), typeof(FixedCellGridView), null, propertyChanged: static (b, _, v) => ((FixedCellGridView)b).Cells.ItemTemplate = (DataTemplate?)v);

    /// <summary>Width of one cell including its right margin.</summary>
    public static readonly BindableProperty CellWidthProperty = BindableProperty.Create(nameof(CellWidth), typeof(double), typeof(FixedCellGridView), 0d, propertyChanged: static (b, _, _) => ((FixedCellGridView)b).Fit(((FixedCellGridView)b).Width));

    public FixedCellGridView()
    {
        InitializeComponent();
    }

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public DataTemplate? ItemTemplate
    {
        get => (DataTemplate?)GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    public double CellWidth
    {
        get => (double)GetValue(CellWidthProperty);
        set => SetValue(CellWidthProperty, value);
    }

    private bool _fitQueued;

    // An override, not a SizeChanged subscription: nothing to unsubscribe. Our own width is the parent's, never the grid's.
    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        Fit(width);
    }

    // The grid's span and width change in the next turn, never inside the layout pass that reported the size.
    private void Fit(double width)
    {
        if (width <= 0 || CellWidth <= 0 || _fitQueued)
            return;

        var columns = Math.Max(1, (int)Math.Floor((width - LeftInset - RightInset) / CellWidth));

        // The whole width, so the left-over space is shared between the columns instead of piling up on the right.
        var block = width - LeftInset - RightInset;
        if (Columns.Span == columns && Math.Abs(Cells.WidthRequest - block) <= 0.5)
            return;

        if (Dispatcher is null)
        {
            Apply(columns, block);
            return;
        }

        _fitQueued = true;
        Dispatcher.Dispatch(() =>
        {
            _fitQueued = false;
            if (Handler is not null)
                Apply(columns, block);
        });
    }

    private void Apply(int columns, double block)
    {
        CrashTrail.Default.Mark("grid", $"fit columns={columns} block={block:0}");
        if (Columns.Span != columns)
            Columns.Span = columns;

        if (Math.Abs(Cells.WidthRequest - block) > 0.5)
            Cells.WidthRequest = block;
    }
}
