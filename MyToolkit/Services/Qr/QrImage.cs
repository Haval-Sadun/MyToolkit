using QRCoder;

namespace MyToolkit.Services.Qr;

/// <summary>Draws text as a QR code. Platform-free.</summary>
public static class QrImage
{
    /// <summary>A PNG of the code: dark modules on white with a quiet border, which scanners need whatever the app theme is.</summary>
    /// <param name="pixelsPerModule">The size of one square of the code; 12 is crisp on a phone and scales down cleanly.</param>
    public static byte[] Png(string text, int pixelsPerModule = 12)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(pixelsPerModule);
    }
}
