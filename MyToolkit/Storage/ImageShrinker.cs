#if ANDROID
using Android.Graphics;
#elif WINDOWS
using Windows.Foundation;
using Windows.Graphics.Imaging;
#endif

namespace MyToolkit.Storage;

/// <summary>Shrinks a downloaded image in place: the platforms decode an image at its full size, so a screen of large covers costs memory (Android once passed its limit on 4000 px covers) and a slow first render. Pass <see cref="ShrinkAsync(string)"/> to <see cref="ImageDiskCache"/>; other platforms leave the file as it is.</summary>
public static class ImageShrinker
{
    /// <summary>The longest side a shrunk image keeps.</summary>
    public const int DefaultMaxPixels = 640;

    public static Task ShrinkAsync(string path) => ShrinkAsync(path, DefaultMaxPixels);

    public static Task ShrinkAsync(string path, int maxPixels)
    {
#if ANDROID
        return Task.Run(() => ShrinkFile(path, maxPixels));
#elif WINDOWS
        return ShrinkFileAsync(path, (uint)maxPixels);
#else
        return Task.CompletedTask;
#endif
    }

#if ANDROID
    private static void ShrinkFile(string path, int maxPixels)
    {
        using var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeFile(path, bounds);
        var longest = Math.Max(bounds.OutWidth, bounds.OutHeight);
        if (longest <= maxPixels)
            return;

        var sample = 1;
        while (longest / (sample * 2) >= maxPixels)
            sample *= 2;

        using var options = new BitmapFactory.Options { InSampleSize = sample };
        using var decoded = BitmapFactory.DecodeFile(path, options);
        if (decoded is null)
            return;

        var scale = (double)maxPixels / Math.Max(decoded.Width, decoded.Height);
        using var sized = scale < 1 ? Bitmap.CreateScaledBitmap(decoded, Math.Max(1, (int)(decoded.Width * scale)), Math.Max(1, (int)(decoded.Height * scale)), true) : null;
        var temp = path + ".s";
        using (var output = File.Create(temp))
            (sized ?? decoded)!.Compress(Bitmap.CompressFormat.Jpeg!, 85, output);

        File.Move(temp, path, overwrite: true);
    }
#elif WINDOWS
    private static async Task ShrinkFileAsync(string path, uint maxPixels)
    {
        var temp = path + ".s";
        try
        {
            if (!await ShrinkToAsync(path, temp, maxPixels).ConfigureAwait(false))
                return;

            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    // False when the picture is small enough already.
    private static async Task<bool> ShrinkToAsync(string path, string temp, uint maxPixels)
    {
        BitmapDecoder decoder;
        SoftwareBitmap bitmap;
        await using (var input = File.OpenRead(path))
        {
            decoder = await BitmapDecoder.CreateAsync(input.AsRandomAccessStream());
            var longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
            if (longest <= maxPixels)
                return false;

            var scale = (double)maxPixels / longest;
            var transform = new BitmapTransform
            {
                ScaledWidth = Math.Max(1, (uint)(decoder.PixelWidth * scale)),
                ScaledHeight = Math.Max(1, (uint)(decoder.PixelHeight * scale)),
                InterpolationMode = BitmapInterpolationMode.Fant,
            };
            bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, transform, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
        }

        using (bitmap)
        await using (var output = File.Create(temp))
        {
            var quality = new BitmapPropertySet { ["ImageQuality"] = new BitmapTypedValue(0.85f, PropertyType.Single) };
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, output.AsRandomAccessStream(), quality);
            encoder.SetSoftwareBitmap(bitmap);
            await encoder.FlushAsync();
        }

        return true;
    }
#endif
}
