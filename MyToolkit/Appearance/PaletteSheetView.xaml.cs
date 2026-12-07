using MyToolkit.Theme;

namespace MyToolkit.Appearance;

/// <summary>Body of the color theme sheet: round swatches over one large preview. Read <see cref="Selected"/> after the sheet closes.</summary>
public partial class PaletteSheetView : ContentView
{
    private readonly PaletteSheetViewModel _viewModel;

    public PaletteSheetView(IReadOnlyList<ColorPalette> palettes, ColorPalette selected)
    {
        InitializeComponent();
        _viewModel = new PaletteSheetViewModel(palettes, selected);
        BindingContext = _viewModel;
    }

    public ColorPalette Selected => _viewModel.Selected;
}
