using System.Windows.Input;
using MyToolkit.Controls.Sheets;
using MyToolkit.Localization;
using MyToolkit.Services.Popups;

namespace MyToolkit.Backup;

/// <summary>One line of the report: what was added and how many.</summary>
public sealed record BackupReportRow(string Glyph, string Label, string Count);

/// <summary>What adding a backup brought in, one row per kind that is not zero.</summary>
public partial class BackupReportSheetView : ContentView, ISheetFooterProvider
{
    public BackupReportSheetView(BackupMergeResult result, string restartNote, Action<bool> close)
    {
        Resources["OnPrimaryColor"] = SheetColors.OnPrimary();

        Rows = BuildRows(result);
        RestartNote = restartNote;
        DoneCommand = new Command(() => close(true));

        InitializeComponent();
        BindingContext = this;
        var footer = (Button)Resources["Footer"];
        footer.TextColor = (Color)Resources["OnPrimaryColor"];
        footer.BindingContext = this;
        Footer = footer;
    }

    public IReadOnlyList<BackupReportRow> Rows { get; }

    public string RestartNote { get; }

    public ICommand DoneCommand { get; }

    /// <summary>The pinned Done button.</summary>
    public View? Footer { get; }

    private static List<BackupReportRow> BuildRows(BackupMergeResult result) => result.Rows.Where(row => row.Count > 0).Select(row => new BackupReportRow(row.Glyph, Localizer.Get(row.LabelKey), row.Count.ToString("N0"))).ToList();
}
