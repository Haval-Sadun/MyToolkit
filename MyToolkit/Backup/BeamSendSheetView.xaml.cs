using MyToolkit.Services.Beam;

namespace MyToolkit.Backup;

/// <summary>Body of the "send over Wi-Fi" sheet. The beam runs while it is on screen and stops when it goes.</summary>
public partial class BeamSendSheetView : ContentView
{
    private readonly BeamSendSheetViewModel _viewModel;

    public BeamSendSheetView(BeamSender sender, string code, string address, string link, Action<BeamOutcome?> close)
    {
        InitializeComponent();
        _viewModel = new BeamSendSheetViewModel(sender, code, address, link, close);
        BindingContext = _viewModel;
        Loaded += OnLoaded;
    }

    private void OnLoaded(object? sender, EventArgs e) => _viewModel.Start();

    // Unloaded isn't guaranteed when the popup is torn down, and an open beam is a code left open on the network: stop on handler removal.
    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);
        if (args.NewHandler is not null)
            return;

        Loaded -= OnLoaded;
        _viewModel.Dispose();
    }
}
