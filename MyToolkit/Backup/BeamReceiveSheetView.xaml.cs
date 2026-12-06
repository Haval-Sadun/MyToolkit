using MyToolkit.Controls.Sheets;

namespace MyToolkit.Backup;

/// <summary>Body of the "receive over Wi-Fi" sheet: the code, and the sender's address when it is not found by itself.</summary>
public partial class BeamReceiveSheetView : ContentView
{
    public BeamReceiveSheetView(Action<BeamTarget?> close)
    {
        // OnPrimaryColor is a palette-derived token the sleep sheet also sets by hand.
        var primary = Application.Current?.Resources.TryGetValue("PrimaryColor", out var value) == true ? value as Color : null;
        Resources["OnPrimaryColor"] = SheetColors.ContrastOn(primary);

        InitializeComponent();
        BindingContext = new BeamReceiveSheetViewModel(close);
    }
}
