using Engine.Graphics.Resources;
using Engine.Graphics3D.Models;

namespace Engine.Tests.Graphics3D;

public sealed class ModelImageDataTests
{
    [Fact]
    public void Constructor_StoresImageData()
    {
        byte[] bytes = [1, 2, 3, 4];

        var image = new ModelImageData(
            bytes,
            name: "Albedo",
            mimeType: "image/png");

        Assert.Equal("Albedo", image.Name);
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal(4, image.SizeBytes);
        Assert.Equal(bytes, image.EncodedData.ToArray());
    }

    [Fact]
    public void Constructor_CopiesInputData()
    {
        byte[] bytes = [1, 2, 3];

        var image = new ModelImageData(bytes);

        bytes[0] = 99;

        Assert.Equal(
            new byte[] { 1, 2, 3 },
            image.EncodedData.ToArray());
    }

    [Fact]
    public void Constructor_RejectsEmptyImageData()
    {
        Assert.Throws<ArgumentException>(() =>
            new ModelImageData(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void Constructor_RejectsEmptyMimeType()
    {
        Assert.Throws<ArgumentException>(() =>
            new ModelImageData(
                [1],
                mimeType: " "));
    }
}

public sealed class ModelSamplerDataTests
{
    [Fact]
    public void Default_HasExpectedValues()
    {
        var sampler = ModelSamplerData.Default;

        Assert.Null(sampler.MinificationFilter);
        Assert.Null(sampler.MagnificationFilter);
        Assert.Equal(TextureWrapMode.Repeat, sampler.WrapS);
        Assert.Equal(TextureWrapMode.Repeat, sampler.WrapT);
    }

    [Fact]
    public void Constructor_StoresProvidedValues()
    {
        var sampler = new ModelSamplerData(
            TextureFilter.LinearMipmapLinear,
            TextureFilter.Linear,
            TextureWrapMode.MirroredRepeat,
            TextureWrapMode.ClampToEdge);

        Assert.Equal(
            TextureFilter.LinearMipmapLinear,
            sampler.MinificationFilter);

        Assert.Equal(
            TextureFilter.Linear,
            sampler.MagnificationFilter);

        Assert.Equal(
            TextureWrapMode.MirroredRepeat,
            sampler.WrapS);

        Assert.Equal(
            TextureWrapMode.ClampToEdge,
            sampler.WrapT);
    }

    [Fact]
    public void Constructor_RejectsInvalidMinificationFilter()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelSamplerData(
                minificationFilter: (TextureFilter)999));
    }

    [Fact]
    public void Constructor_RejectsMipmapMagnificationFilter()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelSamplerData(
                magnificationFilter:
                    TextureFilter.LinearMipmapLinear));
    }

    [Fact]
    public void Constructor_RejectsInvalidWrapMode()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelSamplerData(
                wrapS: (TextureWrapMode)999));
    }
}

public sealed class ModelDataTextureTests
{
    private static ModelData CreateModel(
        ModelImageData[] images,
        ModelSamplerData[] samplers,
        ModelTextureData[] textures)
    {
        return new ModelData(
            Array.Empty<ModelSceneData>(),
            Array.Empty<ModelNodeData>(),
            Array.Empty<ModelMeshData>(),
            Array.Empty<ModelMaterialData>(),
            images,
            samplers,
            textures);
    }

    [Fact]
    public void Constructor_StoresTextureTablesAndCopiesArrays()
    {
        var image = new ModelImageData([1, 2, 3]);
        var sampler = ModelSamplerData.Default;
        var texture = new ModelTextureData(0, 0);

        var images = new[] { image };
        var samplers = new[] { sampler };
        var textures = new[] { texture };

        var model = CreateModel(images, samplers, textures);

        images[0] = new ModelImageData([9]);
        samplers[0] = new ModelSamplerData();
        textures[0] = new ModelTextureData(0);

        Assert.Equal(1, model.ImageCount);
        Assert.Equal(1, model.SamplerCount);
        Assert.Equal(1, model.TextureCount);

        Assert.Same(image, model.Images.Span[0]);
        Assert.Same(sampler, model.Samplers.Span[0]);
        Assert.Same(texture, model.Textures.Span[0]);
    }

    [Fact]
    public void Constructor_RejectsMissingImage()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateModel(
                Array.Empty<ModelImageData>(),
                Array.Empty<ModelSamplerData>(),
                new[] { new ModelTextureData(0) }));
    }

    [Fact]
    public void Constructor_RejectsMissingSampler()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateModel(
                new[] { new ModelImageData([1]) },
                Array.Empty<ModelSamplerData>(),
                new[] { new ModelTextureData(0, 0) }));
    }

    [Fact]
    public void Constructor_AllowsTextureWithoutSampler()
    {
        var model = CreateModel(
            new[] { new ModelImageData([1, 2]) },
            Array.Empty<ModelSamplerData>(),
            new[] { new ModelTextureData(0) });

        Assert.Equal(1, model.TextureCount);
    }
}

public sealed class ModelTextureDataTests
{
    [Fact]
    public void Constructor_StoresProvidedValues()
    {
        var texture = new ModelTextureData(
            imageIndex: 2,
            samplerIndex: 1,
            name: "AlbedoTexture");

        Assert.Equal(2, texture.ImageIndex);
        Assert.Equal(1, texture.SamplerIndex);
        Assert.Equal("AlbedoTexture", texture.Name);
    }

    [Fact]
    public void Constructor_AllowsMissingSampler()
    {
        var texture = new ModelTextureData(imageIndex: 0);

        Assert.Equal(0, texture.ImageIndex);
        Assert.Null(texture.SamplerIndex);
    }

    [Fact]
    public void Constructor_RejectsNegativeImageIndex()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelTextureData(-1));
    }

    [Fact]
    public void Constructor_RejectsNegativeSamplerIndex()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelTextureData(0, -1));
    }
}