using StbTrueTypeSharp;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using static StbTrueTypeSharp.StbTrueType;

namespace Game.Browser.Integration;

[SupportedOSPlatform("browser")]
public static partial class BrowserFontRasterizationProbe
{
    // Exercise the same managed rasterizer and ranges as OpenGLFontManager,
    // without creating a graphics device or depending on the Desktop backend.
    [JSExport]
    public static string Run(byte[] fontData)
    {
        ArgumentNullException.ThrowIfNull(fontData);

        if (fontData.Length == 0)
        {
            throw new ArgumentException("Font data cannot be empty.", nameof(fontData));
        }

        if (!OperatingSystem.IsBrowser())
        {
            throw new InvalidOperationException("Run this probe in browser-wasm.");
        }

        using var fontInfo = StbTrueType.CreateFont(fontData, 0);

        if (fontInfo is null)
        {
            throw new ArgumentException("Invalid font data.", nameof(fontData));
        }

        if (stbtt_FindGlyphIndex(fontInfo, 'A') == 0 ||
            stbtt_FindGlyphIndex(fontInfo, 'Ж') == 0)
        {
            throw new ArgumentException(
                "Choose a font containing Latin A and Cyrillic Ж.",
                nameof(fontData));
        }

        var latin = BakeAndValidate(fontData, 32, 224, 'A');
        var cyrillic = BakeAndValidate(fontData, 0x0400, 256, 'Ж');

        return $"PASS: browser-wasm rasterization; Latin advance={latin:F2}; " +
               $"Cyrillic advance={cyrillic:F2}.";
    }

    private static float BakeAndValidate(
        byte[] fontData,
        int firstCodepoint,
        int codepointCount,
        int sampleCodepoint)
    {
        const int width = 1024;
        const int height = 1024;
        const float pixelHeight = 18;

        var bitmap = new byte[width * height];
        var glyphs = new stbtt_bakedchar[codepointCount];

        if (!StbTrueType.stbtt_BakeFontBitmap(
                fontData, 0, pixelHeight, bitmap, width, height,
                firstCodepoint, codepointCount, glyphs))
        {
            throw new InvalidOperationException(
                $"Rasterization failed for range U+{firstCodepoint:X4}.");
        }

        var glyph = glyphs[sampleCodepoint - firstCodepoint];

        if (!float.IsFinite(glyph.xadvance) || glyph.xadvance <= 0 ||
            glyph.x0 >= glyph.x1 || glyph.y0 >= glyph.y1 ||
            glyph.x1 > width || glyph.y1 > height)
        {
            throw new InvalidOperationException(
                $"Invalid baked glyph metrics for U+{sampleCodepoint:X4}.");
        }

        for (var y = (int)glyph.y0; y < glyph.y1; y++)
        {
            for (var x = (int)glyph.x0; x < glyph.x1; x++)
            {
                if (bitmap[y * width + x] != 0)
                {
                    return glyph.xadvance;
                }
            }
        }

        throw new InvalidOperationException(
            $"The glyph bitmap is empty for U+{sampleCodepoint:X4}.");
    }
}
