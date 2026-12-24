using Engine.Core.Math;

namespace Engine.Graphics.Fonts;

public static class TextGlyphLayout
{
    public static void Build(
        IFontManager fonts,
        FontHandle font,
        string text,
        float fontSize,
        Vector2 position,
        List<PositionedGlyph> destination)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(destination);

        destination.Clear();

        if (string.IsNullOrEmpty(text) ||
            !float.IsFinite(fontSize) ||
            fontSize <= 0.0f ||
            !fonts.Exists(font))
        {
            return;
        }

        var metrics = fonts.GetMetrics(font);

        if (!float.IsFinite(metrics.LineHeight) ||
            metrics.LineHeight <= 0.0f)
        {
            return;
        }

        var scale =
            fontSize / metrics.LineHeight;

        var baseline =
            position.Y +
            metrics.Ascent * scale;

        var x = position.X;

        var previousCodepoint = -1;

        foreach (var rune in text.EnumerateRunes())
        {
            var codepoint = rune.Value;

            if (codepoint == '\n')
            {
                x = position.X;

                baseline +=
                    metrics.LineHeight * scale;

                previousCodepoint = -1;

                continue;
            }

            if (codepoint == '\r')
            {
                continue;
            }

            if (previousCodepoint >= 0)
            {
                x += fonts.GetKerning(
                    font,
                    previousCodepoint,
                    codepoint) * scale;
            }

            var glyph =
                fonts.GetGlyph(
                    font,
                    codepoint);

            if (glyph.Texture.IsValid &&
                glyph.Size.X > 0.0f &&
                glyph.Size.Y > 0.0f)
            {
                var bounds = new Rectangle(
                    x + glyph.Bearing.X * scale,
                    baseline + glyph.Bearing.Y * scale,
                    glyph.Size.X * scale,
                    glyph.Size.Y * scale);

                destination.Add(
                    new PositionedGlyph(
                        glyph.Texture,
                        bounds,
                        glyph.UV));
            }

            x += glyph.Advance * scale;

            previousCodepoint = codepoint;
        }
    }
}
