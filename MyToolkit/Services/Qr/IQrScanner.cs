namespace MyToolkit.Services.Qr;

/// <summary>Reads one QR code with the device's camera. Where the platform has no scanner, <see cref="IsAvailable"/> is false and the app lets the user type the code instead. An app registers the implementation its platform has (on Android, Google's code scanner screen); the toolkit ships none so it does not force Play Services on every app.</summary>
public interface IQrScanner
{
    bool IsAvailable { get; }

    /// <summary>The text of the scanned code; null when the user backed out. Throws when the scanner could not be started (no Google Play Services, no camera).</summary>
    Task<string?> ScanAsync(CancellationToken cancellationToken);
}

/// <summary>For platforms without a scanner (Windows): not available, so the screen offers typing.</summary>
public sealed class NoQrScanner : IQrScanner
{
    public bool IsAvailable => false;

    public Task<string?> ScanAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}
