using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyToolkit.Localization;

namespace MyToolkit.Backup;

/// <summary>The "import from a link" sheet: Import checks the link and shows what is wrong in red instead of closing on bad input.</summary>
public sealed partial class BackupLinkSheetViewModel(Action<Uri?> close) : ObservableObject
{
    [ObservableProperty]
    public partial string Link { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string Error { get; set; } = string.Empty;

    public bool HasError => Error.Length > 0;

    partial void OnLinkChanged(string value) => Error = string.Empty;

    [RelayCommand]
    private void Import()
    {
        var text = Link.Trim();
        if (text.Length == 0)
        {
            Error = Localizer.Get("Toolkit_Backup_LinkFill");
            return;
        }

        if (!BackupLink.TryNormalize(text, out var address))
        {
            Error = Localizer.Get("Toolkit_Backup_LinkBad");
            return;
        }

        close(address);
    }
}
