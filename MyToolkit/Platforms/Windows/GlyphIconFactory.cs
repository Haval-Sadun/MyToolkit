using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
// MAUI's global usings collide with System.Drawing's own Icon/Color/Font here.
using Icon = System.Drawing.Icon;
using Color = System.Drawing.Color;
using Font = System.Drawing.Font;

namespace MyToolkit.Platforms.Windows;

/// <summary>Renders a MaterialIcons glyph to a small <see cref="Icon"/> for the
/// taskbar thumbnail toolbar, which needs a real HICON — uses the toolkit's MaterialIcons font instead of
/// shipping separate .ico assets.</summary>
public static class GlyphIconFactory
{
    private static readonly PrivateFontCollection Fonts = new();
    private static FontFamily? _materialIcons;

    private static FontFamily MaterialIcons => _materialIcons ??= LoadFont();

    private static FontFamily LoadFont()
    {
        // The toolkit's embedded font, copied to unmanaged memory the collection keeps for the process.
        using var stream = typeof(GlyphIconFactory).Assembly.GetManifestResourceStream("MyToolkit.Fonts.MaterialIcons-Regular.ttf") ?? throw new InvalidOperationException("MaterialIcons font is not embedded.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        var memory = System.Runtime.InteropServices.Marshal.AllocCoTaskMem(bytes.Length);
        System.Runtime.InteropServices.Marshal.Copy(bytes, 0, memory, bytes.Length);
        Fonts.AddMemoryFont(memory, bytes.Length);
        return Fonts.Families[0];
    }

    /// <summary>Callers should create a small fixed set of these once (not per state update), cache them and Dispose them — the returned icon owns its own handle (a copy; the temporary HICON is destroyed here).</summary>
    /// <remarks>32px, not the classically-documented 16px — a 16px source rendered on a modern high-DPI
    /// taskbar looked tiny/blurry; a higher-resolution source gives Explorer real detail to scale from.</remarks>
    /// <param name="scale">Shrinks glyphs that fill more of the Material grid (heart, shuffle) to match the media-control glyphs.</param>
    public static Icon CreateGlyphIcon(string glyph, Color color, int size = 32, float scale = 1f)
    {
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var font = new Font(MaterialIcons, size * 0.9f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(color);
            var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(glyph, font, brush, new RectangleF(0, 0, size, size), format);
        }

        var hicon = bitmap.GetHicon();
        try
        {
            using var temporary = Icon.FromHandle(hicon);
            return (Icon)temporary.Clone();
        }
        finally
        {
            DestroyIcon(hicon);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
