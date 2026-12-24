using Engine.Graphics.Fonts;
using Engine.Graphics.Resources;
using Engine.Core.Math;

namespace Engine.Tests.Graphics.Fonts;

public sealed class FontManagerTests
{
    private static byte[] LoadFont()
    {
        return File.ReadAllBytes(
            Path.Combine(
                AppContext.BaseDirectory,
                "Graphics",
                "Fonts",
                "Assets",
                "DejaVuSans.ttf"));
    }

    [Fact]
    public void TextGlyphLayout_AppliesScaleAndBaseline()
    {
        using var manager =
            new FontManager(new TestTextureManager());

        var font = manager.Create(
            LoadFont(),
            new FontDescription(18));

        var metrics = manager.GetMetrics(font);
        var glyph = manager.GetGlyph(font, 'A');

        var position = new Vector2(100.0f, 50.0f);
        var fontSize = metrics.LineHeight * 2.0f;

        var result = new List<PositionedGlyph>();

        TextGlyphLayout.Build(
            manager,
            font,
            "A",
            fontSize,
            position,
            result);

        var positioned = Assert.Single(result);

        Assert.Equal(glyph.Texture, positioned.Texture);
        Assert.Equal(glyph.UV, positioned.UV);

        Assert.Equal(
            position.X + glyph.Bearing.X * 2.0f,
            positioned.Bounds.X,
            4);

        Assert.Equal(
            position.Y +
            (metrics.Ascent + glyph.Bearing.Y) * 2.0f,
            positioned.Bounds.Y,
            4);

        Assert.Equal(
            glyph.Size.X * 2.0f,
            positioned.Bounds.Width,
            4);

        Assert.Equal(
            glyph.Size.Y * 2.0f,
            positioned.Bounds.Height,
            4);
    }

    [Fact]
    public void TextGlyphLayout_AppliesKerning()
    {
        using var manager =
            new FontManager(new TestTextureManager());

        var font = manager.Create(
            LoadFont(),
            new FontDescription(18));

        var metrics = manager.GetMetrics(font);

        var first = manager.GetGlyph(font, 'A');
        var second = manager.GetGlyph(font, 'V');

        var kerning = manager.GetKerning(
            font,
            'A',
            'V');

        var result = new List<PositionedGlyph>();

        TextGlyphLayout.Build(
            manager,
            font,
            "AV",
            metrics.LineHeight,
            Vector2.Zero,
            result);

        Assert.Equal(2, result.Count);

        Assert.Equal(
            first.Advance +
            kerning +
            second.Bearing.X,
            result[1].Bounds.X,
            4);
    }

    [Fact]
    public void TextGlyphLayout_SpaceAdvancesWithoutGeometry()
    {
        using var manager =
            new FontManager(new TestTextureManager());

        var font = manager.Create(
            LoadFont(),
            new FontDescription(18));

        var metrics = manager.GetMetrics(font);

        var prefix = manager.MeasureText(font, "A ");
        var second = manager.GetGlyph(font, 'V');

        var result = new List<PositionedGlyph>();

        TextGlyphLayout.Build(
            manager,
            font,
            "A V",
            metrics.LineHeight,
            Vector2.Zero,
            result);

        Assert.Equal(2, result.Count);

        Assert.Equal(
            prefix.Width +
            manager.GetKerning(font, ' ', 'V') +
            second.Bearing.X,
            result[1].Bounds.X,
            4);
    }

    [Fact]
    public void TextGlyphLayout_ClearsDestination()
    {
        using var manager =
            new FontManager(new TestTextureManager());

        var font = manager.Create(
            LoadFont(),
            new FontDescription(18));

        var result = new List<PositionedGlyph>();

        TextGlyphLayout.Build(
            manager,
            font,
            "ABC",
            18.0f,
            Vector2.Zero,
            result);

        Assert.Equal(3, result.Count);

        TextGlyphLayout.Build(
            manager,
            font,
            "A",
            18.0f,
            Vector2.Zero,
            result);

        Assert.Single(result);

        TextGlyphLayout.Build(
            manager,
            font,
            string.Empty,
            18.0f,
            Vector2.Zero,
            result);

        Assert.Empty(result);
    }

    [Theory]
    [InlineData(0.0f)]
    [InlineData(-1.0f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void TextGlyphLayout_RejectsInvalidFontSize(
    float fontSize)
    {
        using var manager =
            new FontManager(new TestTextureManager());

        var font = manager.Create(
            LoadFont(),
            new FontDescription(18));

        var result = new List<PositionedGlyph>();

        TextGlyphLayout.Build(
            manager,
            font,
            "ABC",
            fontSize,
            Vector2.Zero,
            result);

        Assert.Empty(result);
    }

    [Fact]
    public void Create_ProvidesGlyphsAndMetrics()
    {
        var textures = new TestTextureManager();

        using var manager = new FontManager(textures);

        var font = manager.Create(
            LoadFont(),
            new FontDescription(18));

        Assert.True(manager.Exists(font));
        Assert.False(manager.DefaultFont.IsValid);

        var latin = manager.GetGlyph(font, 'A');
        var cyrillic = manager.GetGlyph(font, 'Ж');

        Assert.True(latin.Texture.IsValid);
        Assert.True(latin.Advance > 0);

        Assert.True(cyrillic.Texture.IsValid);
        Assert.True(cyrillic.Advance > 0);

        var metrics = manager.GetMetrics(font);

        Assert.True(metrics.Ascent > 0);
        Assert.True(metrics.Descent < 0);
        Assert.True(metrics.LineHeight > 0);
    }

    [Fact]
    public void MeasureText_AppliesKerning()
    {
        using var manager =
            new FontManager(new TestTextureManager());

        var font = manager.Create(
            LoadFont(),
            new FontDescription(18));

        var a = manager.GetGlyph(font, 'A');
        var v = manager.GetGlyph(font, 'V');

        var kerning =
            manager.GetKerning(font, 'A', 'V');

        Assert.True(kerning < 0);

        var measured =
            manager.MeasureText(font, "AV");

        Assert.Equal(
            a.Advance + kerning + v.Advance,
            measured.Width,
            4);
    }

    [Fact]
    public void GetGlyph_MissingCodepointUsesFallback()
    {
        using var manager =
            new FontManager(new TestTextureManager());

        var font = manager.Create(
            LoadFont(),
            new FontDescription(18));

        const int missingCodepoint = 0x10FFFF;

        Assert.Equal(
            manager.GetGlyph(font, '?'),
            manager.GetGlyph(font, missingCodepoint));

        Assert.Equal(
            manager.GetKerning(font, '?', 'A'),
            manager.GetKerning(font, missingCodepoint, 'A'));
    }

    [Theory]
    [InlineData(4097, 1024)]
    [InlineData(1024, 4097)]
    public void Create_RejectsOversizedAtlas(
        int width,
        int height)
    {
        var textures = new TestTextureManager();

        using var manager = new FontManager(textures);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => manager.Create(
                new byte[] { 1 },
                new FontDescription(
                    18,
                    width,
                    height)));

        Assert.Equal(0, textures.CreateCalls);
    }

    [Theory]
    [InlineData(0xD800, 1)]
    [InlineData(0xD7FF, 2)]
    [InlineData(0x10FFFF, 2)]
    public void Validate_RejectsInvalidUnicodeRange(
        int first,
        int count)
    {
        var range =
            new FontCodepointRange(first, count);

        Assert.Throws<ArgumentOutOfRangeException>(
            range.Validate);
    }

    [Fact]
    public void Create_FailureReleasesCreatedTextures()
    {
        var textures = new TestTextureManager
        {
            FailCreateAt = 2
        };

        using var manager = new FontManager(textures);

        Assert.Throws<InvalidOperationException>(
            () => manager.Create(
                LoadFont(),
                new FontDescription(18)));

        Assert.Equal(2, textures.CreateCalls);
        Assert.Equal(1, textures.DestroyCalls);
        Assert.Equal(0, textures.ActiveCount);
    }

    [Fact]
    public void Destroy_ReleasesTexturesAndInvalidatesFont()
    {
        var textures = new TestTextureManager();

        using var manager = new FontManager(textures);

        var font = manager.Create(
            LoadFont(),
            new FontDescription(18));

        var count = textures.ActiveCount;

        Assert.True(count > 0);

        manager.Destroy(font);
        manager.Destroy(font);

        Assert.False(manager.Exists(font));
        Assert.Equal(0, textures.ActiveCount);
        Assert.Equal(count, textures.DestroyCalls);

        Assert.Throws<KeyNotFoundException>(
            () => manager.GetGlyph(font, 'A'));
    }

    [Fact]
    public void Destroy_FailureStillInvalidatesFont()
    {
        var textures = new TestTextureManager();

        using var manager = new FontManager(textures);

        var font = manager.Create(
            LoadFont(),
            new FontDescription(18));

        var count = textures.ActiveCount;

        Assert.True(count >= 2);

        textures.FailDestroyAt = 1;

        Assert.Throws<AggregateException>(
            () => manager.Destroy(font));

        Assert.False(manager.Exists(font));
        Assert.Equal(count, textures.DestroyCalls);
    }

    [Fact]
    public void Dispose_ReleasesAllFonts()
    {
        var textures = new TestTextureManager();

        using var manager = new FontManager(textures);

        var font = manager.Create(
            LoadFont(),
            new FontDescription(18));

        manager.Create(
            LoadFont(),
            new FontDescription(24));

        var count = textures.ActiveCount;

        manager.Dispose();
        manager.Dispose();

        Assert.Equal(0, textures.ActiveCount);
        Assert.Equal(count, textures.DestroyCalls);

        Assert.Throws<ObjectDisposedException>(
            () => manager.Exists(font));
    }

    private sealed class TestTextureManager :
        ITextureManager
    {
        private readonly Dictionary<
            TextureHandle,
            TextureDescription> _textures = new();

        private uint _nextId = 1;

        public int CreateCalls { get; private set; }

        public int DestroyCalls { get; private set; }

        public int ActiveCount => _textures.Count;

        public int FailCreateAt { get; set; }

        public int FailDestroyAt { get; set; }

        public TextureHandle Create(
            TextureDescription description)
        {
            CreateCalls++;

            if (CreateCalls == FailCreateAt)
            {
                throw new InvalidOperationException(
                    "Simulated texture creation failure.");
            }

            var handle =
                new TextureHandle(_nextId++);

            _textures.Add(
                handle,
                description);

            return handle;
        }

        public TextureHandle Create(TextureData data)
        {
            return Create(data.Description);
        }

        public bool Exists(TextureHandle texture)
        {
            return _textures.ContainsKey(texture);
        }

        public TextureDescription GetDescription(
            TextureHandle texture)
        {
            return _textures[texture];
        }

        public void Destroy(TextureHandle texture)
        {
            DestroyCalls++;

            if (DestroyCalls == FailDestroyAt)
            {
                throw new InvalidOperationException(
                    "Simulated texture destruction failure.");
            }

            _textures.Remove(texture);
        }
    }
}
