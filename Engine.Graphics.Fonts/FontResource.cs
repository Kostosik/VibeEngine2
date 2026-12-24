using Engine.Graphics.Resources;
using static StbTrueTypeSharp.StbTrueType;

namespace Engine.Graphics.Fonts;

internal sealed class FontResource : IDisposable
{
    private bool _disposed;
    public FontResource(
        FontHandle handle,
        FontDescription description,
        FontMetrics metrics,
        Dictionary<int, FontGlyph> glyphs,
        IReadOnlyList<TextureHandle> textures,
        stbtt_fontinfo fontInfo,
        float scale)
    {
        Handle = handle;
        Description = description;
        Metrics = metrics;
        Glyphs = glyphs;
        Textures = textures;
        FontInfo = fontInfo;
        Scale = scale;
    }

    public FontHandle Handle { get; }

    public FontDescription Description { get; }

    public FontMetrics Metrics { get; }

    public IReadOnlyDictionary<int, FontGlyph> Glyphs { get; }

    public IReadOnlyList<TextureHandle> Textures { get; }

    public stbtt_fontinfo FontInfo { get; }

    public float Scale { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        FontInfo.Dispose();
    }
}
