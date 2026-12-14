using Engine.Content;
using Engine.Core.Assets;
using Engine.Core.Math;
using Engine.Graphics.Resources;
using Engine.Graphics3D;
using Engine.Graphics3D.Models;
using Engine.Graphics3D.Resources;

namespace Engine.Tests.Graphics3D.Models;

public sealed class ModelResourceTextureIntegrationTests
{
    private static readonly AssetPath TestPath =
        new("Models/textured.glb");

    [Fact]
    public void Load_UploadsTextureVariants_AndUnloadReleasesResources()
    {
        var model = CreateTexturedModel();

        var content = new FakeContentManager(model);
        var meshes = new FakeMeshManager();
        var textures = new FakeTextureManager();

        using var manager = new ModelResourceManager(
            content,
            meshes,
            textures);

        var resource = manager.Load(TestPath);

        Assert.True(resource.TryGetTexture(
            0,
            TextureColorSpace.Srgb,
            out var baseColor));

        Assert.True(resource.TryGetTexture(
            0,
            TextureColorSpace.Linear,
            out var metallicRoughness));

        Assert.NotEqual(baseColor, metallicRoughness);
        Assert.True(textures.Exists(baseColor));
        Assert.True(textures.Exists(metallicRoughness));

        Assert.Equal(2, textures.LiveCount);
        Assert.Equal(1, meshes.LiveCount);

        Assert.True(manager.Unload(TestPath));

        Assert.Equal(0, textures.LiveCount);
        Assert.Equal(0, meshes.LiveCount);
        Assert.Equal(1, content.UnloadCount);
    }

    [Fact]
    public void Unload_WhenTextureDestroyFails_CanRetry()
    {
        var content = new FakeContentManager(CreateTexturedModel());
        var meshes = new FakeMeshManager();
        var textures = new FakeTextureManager();

        using var manager = new ModelResourceManager(
            content,
            meshes,
            textures);

        var resource = manager.Load(TestPath);

        var texture = resource.GetTexture(
            0,
            TextureColorSpace.Srgb);

        textures.FailNextDestroy(texture);

        Assert.Throws<AggregateException>(
            () => manager.Unload(TestPath));

        Assert.True(manager.IsLoaded(TestPath));
        Assert.Equal(0, content.UnloadCount);

        // Mesh освобождён, несмотря на ошибку текстуры.
        Assert.Equal(0, meshes.LiveCount);

        // Текстура сохранена для повторной попытки.
        Assert.True(textures.Exists(texture));

        Assert.True(manager.Unload(TestPath));

        Assert.False(manager.IsLoaded(TestPath));
        Assert.False(textures.Exists(texture));

        Assert.Equal(3, textures.DestroyAttemptCount);
        Assert.Equal(1, content.UnloadCount);
    }

    [Fact]
    public void Load_WhenTextureCreationFails_ReleasesMeshesAndContent()
    {
        var content = new FakeContentManager(CreateTexturedModel());
        var meshes = new FakeMeshManager();

        var textures = new FakeTextureManager
        {
            ThrowOnCreate = true
        };

        using var manager = new ModelResourceManager(
            content,
            meshes,
            textures);

        Assert.Throws<InvalidOperationException>(
            () => manager.Load(TestPath));

        Assert.False(manager.IsLoaded(TestPath));

        Assert.Equal(0, meshes.LiveCount);
        Assert.Equal(0, textures.LiveCount);

        Assert.Equal(1, content.LoadCount);
        Assert.Equal(1, content.UnloadCount);
    }

    private static ModelData CreateTexturedModel()
    {
        var vertices = new[]
        {
            new Vertex3D(
                new Vector3(0, 0, 0),
                Vector3.UnitY,
                Vector2.Zero),

            new Vertex3D(
                new Vector3(1, 0, 0),
                Vector3.UnitY,
                Vector2.UnitX),

            new Vertex3D(
                new Vector3(0, 1, 0),
                Vector3.UnitY,
                Vector2.UnitY)
        };

        var geometry = new MeshData(
            vertices,
            new uint[] { 0, 1, 2 });

        var mesh = new ModelMeshData(
        [
            new ModelPrimitiveData(geometry, materialIndex: 0)
        ]);

        var material = new ModelMaterialData(
            baseColorTexture: new ModelTextureInfoData(0),
            metallicRoughnessTexture: new ModelTextureInfoData(0));

        var image = new ModelImageData(CreatePng());

        return new ModelData(
            scenes: Array.Empty<ModelSceneData>(),
            nodes: Array.Empty<ModelNodeData>(),
            meshes: [mesh],
            materials: [material],
            images: [image],
            samplers: Array.Empty<ModelSamplerData>(),
            textures: [new ModelTextureData(0)]);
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

    private sealed class FakeContentManager : IContentManager
    {
        private readonly ModelData _model;

        public int LoadCount { get; private set; }

        public int UnloadCount { get; private set; }

        public FakeContentManager(ModelData model)
        {
            _model = model;
        }

        public T Load<T>(AssetPath path)
            where T : class
        {
            if (typeof(T) != typeof(ModelData))
                throw new InvalidOperationException();

            LoadCount++;

            return (T)(object)_model;
        }

        public T Reload<T>(AssetPath path)
            where T : class
        {
            throw new NotSupportedException();
        }

        public bool IsLoaded<T>(AssetPath path)
            where T : class
        {
            return typeof(T) == typeof(ModelData) &&
                   LoadCount > UnloadCount;
        }

        public bool Unload<T>(AssetPath path)
            where T : class
        {
            if (typeof(T) != typeof(ModelData) ||
                LoadCount <= UnloadCount)
            {
                return false;
            }

            UnloadCount++;

            return true;
        }

        public void ClearCache()
        {
        }

        public ValueTask<T> LoadAsync<T>(
            AssetPath path,
            CancellationToken cancellationToken = default)
            where T : class
        {
            return ValueTask.FromResult(Load<T>(path));
        }

        public IReadOnlyList<ContentAssetReference> GetSourceDependents(
            AssetPath sourcePath)
        {
            return Array.Empty<ContentAssetReference>();
        }
    }

    private sealed class FakeMeshManager : IMeshManager
    {
        private readonly Dictionary<MeshHandle, MeshDescription> _meshes = new();

        private uint _nextHandle = 1;

        public int LiveCount => _meshes.Count;

        public MeshHandle Create(
            MeshData mesh,
            GraphicsBufferUsage usage = GraphicsBufferUsage.Static)
        {
            var handle = new MeshHandle(_nextHandle++);

            _meshes.Add(
                handle,
                new MeshDescription(
                    mesh.VertexCount,
                    mesh.IndexCount,
                    mesh.Layout,
                    usage));

            return handle;
        }

        public bool Exists(MeshHandle mesh)
        {
            return _meshes.ContainsKey(mesh);
        }

        public MeshDescription GetDescription(MeshHandle mesh)
        {
            return _meshes[mesh];
        }

        public void Destroy(MeshHandle mesh)
        {
            _meshes.Remove(mesh);
        }
    }

    private sealed class FakeTextureManager : ITextureManager
    {
        private readonly Dictionary<TextureHandle, TextureDescription> _textures = new();
        private readonly HashSet<TextureHandle> _failNextDestroy = new();

        private uint _nextHandle = 1;

        public int LiveCount => _textures.Count;

        public int DestroyAttemptCount { get; private set; }

        public bool ThrowOnCreate { get; init; }

        public TextureHandle Create(TextureDescription description)
        {
            throw new NotSupportedException();
        }

        public TextureHandle Create(TextureData data)
        {
            if (ThrowOnCreate)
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