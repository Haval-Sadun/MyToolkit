using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyToolkit.Localization;
using MyToolkit.Services.Beam;

namespace MyToolkit.Backup;

/// <summary>What the receive sheet hands back: the code, and the sender's address when one was typed (empty to look for it).</summary>
public sealed record BeamTarget(string Code, string Address);

/// <summary>The typed side of receiving a beam. Connect checks the fields and shows what is wrong in red under each, instead of closing on bad input.</summary>
public sealed partial class BeamReceiveSheetViewModel(Action<BeamTarget?> close) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCodeError))]
    public partial string CodeError { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAddressError))]
    public partial string AddressError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Code { get; set; } = string.Empty;

    // The first three numbers are the same on one Wi-Fi: they are filled in, only the last number and the port are left to type.
    private readonly string _addressStart = LocalStart();

    [ObservableProperty]
    public partial string Address { get; set; } = LocalStart();

    public bool HasCodeError => CodeError.Length > 0;

    public bool HasAddressError => AddressError.Length > 0;

    // A fixed mistake stops being shown as soon as the field is touched.
    partial void OnCodeChanged(string value) => CodeError = string.Empty;

    partial void OnAddressChanged(string value) => AddressError = string.Empty;

    private static string LocalStart() => BeamReceiver.LocalAddress()?.GetAddressBytes() is { Length: 4 } bytes ? $"{bytes[0]}.{bytes[1]}.{bytes[2]}." : string.Empty;

    [RelayCommand]
    private void Connect()
    {
        var code = Code.Trim();
        // Nothing typed after the filled-in start: look for the sender instead.
        var address = Address.Trim() == _addressStart ? string.Empty : Address.Trim();
        CodeError = code.Length == 0 ? Localizer.Get("Toolkit_Backup_BeamFillCode") : code.Length != 6 || !code.All(char.IsAsciiDigit) ? Localizer.Get("Toolkit_Backup_BeamCodeDigits") : string.Empty;
        AddressError = address.Length > 0 && !IPEndPoint.TryParse(address, out _) ? Localizer.Get("Toolkit_Backup_BeamAddressBad") : string.Empty;
        if (HasCodeError || HasAddressError)
            return;

        close(new BeamTarget(code, address));
    }
}
