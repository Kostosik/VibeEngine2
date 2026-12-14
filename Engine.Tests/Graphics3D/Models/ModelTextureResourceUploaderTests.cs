using Engine.Graphics.Resources;
using Engine.Graphics3D.Models;

namespace Engine.Tests.Graphics3D.Models;

public sealed class ModelTextureResourceUploaderTests
{
    [Fact]
    public void Upload_CreatesSeparateColorSpaceVariants()
    {
        var material = new ModelMaterialData(
            baseColorTexture: new ModelTextureInfoData(0),
            metallicRoughnessTexture: new ModelTextureInfoData(0),
            normalTexture: new ModelNormalTextureInfoData(0),
            occlusionTexture: new ModelOcclusionTextureInfoData(0),
            emissiveTexture: new ModelTextureInfoData(0));

        var sampler = new ModelSamplerData(
            minificationFilter: TextureFilter.LinearMipmapLinear,
            magnificationFilter: TextureFilter.Linear,
            wrapS: TextureWrapMode.ClampToEdge,
            wrapT: TextureWrapMode.MirroredRepeat);

        var model = CreateModel(
            [material],
            [new ModelTextureData(0, 0)],
            imageCount: 1,
            samplers: [sampler]);

        var manager = new FakeTextureManager();

        using var resource = new ModelTextureResourceUploader()
            .Upload(model, manager);

        var srgb = resource.GetTexture(0, TextureColorSpace.Srgb);
        var linear = resource.GetTexture(0, TextureColorSpace.Linear);

        Assert.NotEqual(srgb, linear);
        Assert.Equal(2, manager.CreateCount);
        Assert.Equal(2, manager.LiveCount);

        var srgbDescription = manager.GetDescription(srgb);
        var linearDescription = manager.GetDescription(linear);

        Assert.Equal(TextureColorSpace.Srgb, srgbDescription.ColorSpace);
        Assert.Equal(TextureColorSpace.Linear, linearDescription.ColorSpace);

        var expectedSampler = new TextureSamplerDescription(
            TextureFilter.LinearMipmapLinear,
            TextureFilter.Linear,
            TextureWrapMode.ClampToEdge,
            TextureWrapMode.MirroredRepeat);

        Assert.Equal(expectedSampler, srgbDescription.Sampler!.Value);
        Assert.Equal(expectedSampler, linearDescription.Sampler!.Value);

        Assert.True(srgbDescription.GenerateMipmaps);
        Assert.True(linearDescription.GenerateMipmaps);
    }

    [Fact]
    public void Upload_ReusesImageWithSameSamplerAndColorSpace()
    {
        var materials = new[]
        {
            new ModelMaterialData(
                baseColorTexture: new ModelTextureInfoData(0)),

            new ModelMaterialData(
                emissiveTexture: new ModelTextureInfoData(1))
        };

        var model = CreateModel(
            materials,
            [
                new ModelTextureData(0),
                new ModelTextureData(0)
            ],
            imageCount: 1);

        var manager = new FakeTextureManager();

        using var resource = new ModelTextureResourceUploader()
            .Upload(model, manager);

        var first = resource.GetTexture(0, TextureColorSpace.Srgb);
        var second = resource.GetTexture(1, TextureColorSpace.Srgb);

        Assert.Equal(first, second);
        Assert.Equal(1, manager.CreateCount);
        Assert.Equal(1, manager.LiveCount);
    }

    [Fact]
    public void Upload_UsesGltfDefaultSamplerSettings()
    {
        var model = CreateModel(
            [
                new ModelMaterialData(
                    baseColorTexture: new ModelTextureInfoData(0))
            ],
            [new ModelTextureData(0)],
            imageCount: 1);

        var manager = new FakeTextureManager();

        using var resource = new ModelTextureResourceUploader()
            .Upload(model, manager);

        var handle = resource.GetTexture(0, TextureColorSpace.Srgb);
        var description = manager.GetDescription(handle);

        var expectedSampler = new TextureSamplerDescription(
            TextureFilter.LinearMipmapLinear,
            TextureFilter.Linear,
            TextureWrapMode.Repeat,
            TextureWrapMode.Repeat);

        Assert.Equal(expectedSampler, description.Sampler!.Value);
        Assert.True(description.GenerateMipmaps);
    }

    [Fact]
    public void Dispose_WhenTextureDestroyFails_CanRetry()
    {
        var model = CreateModel(
            [
                new ModelMaterialData(
                    baseColorTexture: new ModelTextureInfoData(0))
            ],
            [new ModelTextureData(0)],
            imageCount: 1);

        var manager = new FakeTextureManager();

        var resource = new ModelTextureResourceUploader()
            .Upload(model, manager);

        var handle = resource.GetTexture(0, TextureColorSpace.Srgb);

        manager.FailNextDestroy(handle);

        Assert.Throws<AggregateException>(resource.Dispose);

        Assert.True(manager.Exists(handle));
        Assert.Equal(1, manager.LiveCount);

        Assert.Throws<ObjectDisposedException>(
            () => resource.GetTexture(0, TextureColorSpace.Srgb));

        resource.Dispose();

        Assert.False(manager.Exists(handle));
        Assert.Equal(0, manager.LiveCount);
        Assert.Equal(2, manager.DestroyAttemptCount);
    }

    [Fact]
    public void Upload_WhenSecondTextureCreationFails_ReleasesPreviousTextures()
    {
        var model = CreateModel(
            [
                new ModelMaterialData(
                    baseColorTexture: new ModelTextureInfoData(0),
                    emissiveTexture: new ModelTextureInfoData(1))
            ],
            [
                new ModelTextureData(0),
                new ModelTextureData(1)
            ],
            imageCount: 2);

        var manager = new FakeTextureManager
        {
            ThrowOnCreateCall = 2
        };

        Assert.Throws<InvalidOperationException>(
            () => new ModelTextureResourceUploader()
                .Upload(model, manager));

        Assert.Equal(2, manager.CreateCount);
        Assert.Equal(1, manager.DestroyAttemptCount);
        Assert.Equal(0, manager.LiveCount);
    }

    private static ModelData CreateModel(
        ModelMaterialData[] materials,
        ModelTextureData[] textures,
        int imageCount,
        ModelSamplerData[]? samplers = null)
    {
        var images = Enumerable.Range(0, imageCount)
            .Select(_ => new ModelImageData(CreatePng()))
            .ToArray();

        return new ModelData(
            scenes: Array.Empty<ModelSceneData>(),
            nodes: Array.Empty<ModelNodeData>(),
            meshes: Array.Empty<ModelMeshData>(),
            materials: materials,
            images: images,
            samplers: samplers ?? Array.Empty<ModelSamplerData>(),
            textures: textures);
    }

    private static byte[] CreatePng()
    {
        return
        [
            137, 80, 78, 71, 13, 10, 26, 10,
            0, 0, 0, 13, 73, 72, 68, 82,
            0, 0, 0, 1,
            0, 0, 0, 1,
            8, 6, 0, 0, 0,
            31, 21, 196, 137,
            0, 0, 0, 13,
            73, 68, 65, 84,
            8, 215, 99, 248, 207, 192, 240, 31, 0, 5, 0, 1, 255,
            137, 153, 61, 29,
            0, 0, 0, 0,
            73, 69, 78, 68,
            174, 66, 96, 130
        ];
    }

    private sealed class FakeTextureManager : ITextureManager
    {
        private readonly Dictionary<TextureHandle, TextureDescription> _textures = new();
        private readonly HashSet<TextureHandle> _failNextDestroy = new();

        private uint _nextHandle = 1;

        public int CreateCount { get; private set; }

        public int DestroyAttemptCount { get; private set; }

        public int LiveCount => _textures.Count;

        public int ThrowOnCreateCall { get; init; }

        public TextureHandle Create(TextureDescription description)
        {
            throw new NotSupportedException();
        }

        public TextureHandle Create(TextureData data)
        {
            CreateCount++;

            if (CreateCount == ThrowOnCreateCall)
            {
                throw new InvalidOperationException(
                    "Simulated texture creation failure.");
            }

            var handle = new TextureHandle(_nextHandle++);

            _textures.Add(handle, data.Description);

            return handle;
        }

        public bool Exists(TextureHandle texture)
        {
            return _textures.ContainsKey(texture);
        }

        public TextureDescription GetDescription(TextureHandle texture)
        {
            return _textures[texture];
        }

        public void Destroy(TextureHandle texture)
        {
            DestroyAttemptCount++;

            if (_failNextDestroy.Remove(texture))
            {
                throw new InvalidOperationException(
                    "Simulated texture destruction failure.");
            }

            _textures.Remove(texture);
        }

        public void FailNextDestroy(TextureHandle texture)
        {
            _failNextDestroy.Add(texture);
        }
    }
}