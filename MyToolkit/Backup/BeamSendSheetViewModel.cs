using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyToolkit.Localization;
using MyToolkit.Services.Beam;
using MyToolkit.Services.Qr;

namespace MyToolkit.Backup;

/// <summary>The sending side of a Wi-Fi beam as the sheet shows it: the code to read out, the address as a fallback, and what is happening. Runs the beam while the sheet is open; closing the sheet stops it.</summary>
public sealed partial class BeamSendSheetViewModel : ObservableObject, IDisposable
{
    private readonly BeamSender _sender;
    private readonly Action<BeamOutcome?> _close;
    private readonly CancellationTokenSource _cts = new();
    private Task? _run;
    private bool _disposed;

    public BeamSendSheetViewModel(BeamSender sender, string code, string address, string link, Action<BeamOutcome?> close)
    {
        _sender = sender;
        _close = close;
        Code = $"{code[..3]} {code[3..]}";
        Address = Localizer.Format("Toolkit_Backup_BeamAddress", address);
        var png = QrImage.Png(link);
        Qr = ImageSource.FromStream(() => new MemoryStream(png));
    }

    /// <summary>The code as a picture: the other phone scans it instead of typing.</summary>
    public ImageSource Qr { get; }

    /// <summary>Three and three, easier to read out loud.</summary>
    public string Code { get; }

    public string Address { get; }

    [ObservableProperty]
    public partial string Status { get; set; } = Localizer.Get("Toolkit_Backup_BeamWaiting");

    /// <summary>Starts offering the backup; once.</summary>
    public void Start()
    {
        if (_run is not null || _disposed)
            return;

        _sender.Sending += OnSending;
        _run = RunAsync();
    }

    [RelayCommand]
    private void Stop()
    {
        if (!_disposed)
            _cts.Cancel();
    }

    private void OnSending() => MainThread.BeginInvokeOnMainThread(() => Status = Localizer.Get("Toolkit_Backup_BeamSending"));

    private async Task RunAsync()
    {
        BeamOutcome outcome;
        try
        {
            outcome = await _sender.RunAsync(_cts.Token).ConfigureAwait(false);
        }
        finally
        {
            _sender.Sending -= OnSending;
        }

        if (!_disposed)
            MainThread.BeginInvokeOnMainThread(() => _close(outcome));
    }

    /// <summary>The sheet went away: the beam must not keep a code open on the network.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_run is null)
        {
            _cts.Dispose();
            return;
        }

        // The run ends on the cancel; the source goes with it, never while the run can still use it.
        _cts.Cancel();
        _ = _run.ContinueWith(_ => _cts.Dispose(), TaskScheduler.Default);
    }
}
