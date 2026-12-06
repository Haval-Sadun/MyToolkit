using MyToolkit.Controls.Sheets;

namespace MyToolkit.Backup;

/// <summary>Body of the "import from a link" sheet.</summary>
public partial class BackupLinkSheetView : ContentView
{
    public BackupLinkSheetView(Action<Uri?> close)
    {
        var primary = Application.Current?.Resources.TryGetValue("PrimaryColor", out var value) == true ? value as Color : null;
        Resources["OnPrimaryColor"] = SheetColors.ContrastOn(primary);

        InitializeComponent();
        BindingContext = new BackupLinkSheetViewModel(close);
    }
}
