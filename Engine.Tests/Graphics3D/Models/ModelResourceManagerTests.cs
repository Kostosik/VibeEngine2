using Engine.Content;
using Engine.Core.Assets;
using Engine.Core.Math;
using Engine.Graphics.Resources;
using Engine.Graphics3D;
using Engine.Graphics3D.Models;
using Engine.Graphics3D.Resources;

namespace Engine.Tests.Graphics3D.Models;

public sealed class ModelResourceManagerTests
{
    private static readonly AssetPath TestPath =
        new("Models/test.glb");

    [Fact]
    public void Load_SamePathTwice_ReturnsCachedResource()
    {
        var content = new FakeContentManager(CreateModelData());
        var meshes = new FakeMeshManager();

        using var manager = new ModelResourceManager(content, meshes);

        var first = manager.Load(TestPath);
        var second = manager.Load(TestPath);

        Assert.Same(first, second);
        Assert.Equal(1, content.LoadCount);
        Assert.Equal(0, content.UnloadCount);
        Assert.Equal(1, meshes.CreateCount);
        Assert.Equal(1, meshes.LiveCount);
    }

    [Fact]
    public void Unload_ReleasesGpuAndContentResources()
    {
        var content = new FakeContentManager(CreateModelData());
        var meshes = new FakeMeshManager();

        using var manager = new ModelResourceManager(content, meshes);

        manager.Load(TestPath);

        var result = manager.Unload(TestPath);

        Assert.True(result);
        Assert.False(manager.IsLoaded(TestPath));

        Assert.Equal(1, meshes.DestroyCount);
        Assert.Equal(0, meshes.LiveCount);

        Assert.Equal(1, content.LoadCount);
        Assert.Equal(1, content.UnloadCount);
    }

    [Fact]
    public void Load_WhenUploadFails_ReleasesContentReference()
    {
        var content = new FakeContentManager(CreateModelData());

        var meshes = new FakeMeshManager
        {
            ThrowOnCreate = true
        };

        using var manager = new ModelResourceManager(content, meshes);

        Assert.Throws<InvalidOperationException>(
            () => manager.Load(TestPath));

        Assert.False(manager.IsLoaded(TestPath));

        Assert.Equal(1, content.LoadCount);
        Assert.Equal(1, content.UnloadCount);

        Assert.Equal(1, meshes.CreateCount);
        Assert.Equal(0, meshes.LiveCount);
    }

    [Fact]
    public void Unload_WhenMeshDestroyFails_CanRetry()
    {
        var content = new FakeContentManager(CreateModelData());
        var meshes = new FakeMeshManager();

        using var manager = new ModelResourceManager(content, meshes);

        manager.Load(TestPath);

        meshes.ThrowOnNextDestroy = true;

        Assert.Throws<AggregateException>(
            () => manager.Unload(TestPath));

        // После ошибки ресурс остаётся зарегистрированным.
        Assert.True(manager.IsLoaded(TestPath));

        // Ссылка на CPU-данные ещё не освобождена.
        Assert.Equal(0, content.UnloadCount);

        // GPU-ресурс сохранился для повторной попытки.
        Assert.Equal(1, meshes.LiveCount);

        // Повторная попытка должна завершиться успешно.
        var result = manager.Unload(TestPath);

        Assert.True(result);
        Assert.False(manager.IsLoaded(TestPath));

        Assert.Equal(2, meshes.DestroyCount);
        Assert.Equal(0, meshes.LiveCount);

        Assert.Equal(1, content.UnloadCount);
    }

    private static ModelData CreateModelData()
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

        uint[] indices = [0, 1, 2];

        var geometry = new MeshData(vertices, indices);

        var primitive = new ModelPrimitiveData(geometry);

        var mesh = new ModelMeshData([primitive]);

        return new ModelData(
            Array.Empty<ModelSceneData>(),
            Array.Empty<ModelNodeData>(),
            [mesh],
            Array.Empty<ModelMaterialData>());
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
            {
                throw new InvalidOperationException(
                    $"Unsupported content type: {typeof(T).Name}.");
            }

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
            if (typeof(T) != typeof(ModelData))
                return false;

            if (LoadCount <= UnloadCount)
                return false;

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

        public int CreateCount { get; private set; }

        public int DestroyCount { get; private set; }

        public int LiveCount => _meshes.Count;

        public bool ThrowOnCreate { get; set; }

        public bool ThrowOnNextDestroy { get; set; }

        public MeshHandle Create(
            MeshData mesh,
            GraphicsBufferUsage usage = GraphicsBufferUsage.Static)
        {
            CreateCount++;

            if (ThrowOnCreate)
            {
                throw new InvalidOperationException(
                    "Simulated mesh creation failure.");
            }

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
            DestroyCount++;

            if (ThrowOnNextDestroy)
            {
                ThrowOnNextDestroy = false;

                throw new InvalidOperationException(
                    "Simulated mesh destruction failure.");
            }

            _meshes.Remove(mesh);
        }
    }
}