
using Engine.Core.Math;
using Engine.Graphics.Resources;
using Engine.Graphics3D;
using Engine.Graphics3D.Models;
using Engine.Graphics3D.Resources;

namespace Engine.Tests.Graphics3D;

public sealed class ModelResourceUploaderTests
{
    [Fact]
    public void Upload_MapsAllPrimitives_AndDisposeReleasesHandlesOnce()
    {
        var manager = new RecordingMeshManager();

        var resource = new ModelResourceUploader()
            .Upload(CreateModel(), manager);

        Assert.Equal(3, manager.Created.Count);

        Assert.Equal(
            manager.Created[0],
            resource.GetPrimitiveMesh(0, 0));

        Assert.Equal(
            manager.Created[1],
            resource.GetPrimitiveMesh(0, 1));

        Assert.Equal(
            manager.Created[2],
            resource.GetPrimitiveMesh(1, 0));

        resource.Dispose();
        resource.Dispose();

        Assert.Equal(3, manager.Destroyed.Count);
        Assert.Equal(0, manager.ExistingCount);

        Assert.Throws<ObjectDisposedException>(
            () => resource.GetPrimitiveMesh(0, 0));
    }

    [Fact]
    public void Upload_WhenCreateFails_ReleasesCreatedMeshesInReverseOrder()
    {
        var manager = new RecordingMeshManager
        {
            ThrowOnCreateCall = 3
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => new ModelResourceUploader()
                .Upload(CreateModel(), manager));

        Assert.Equal(
            "Simulated mesh creation failure.",
            exception.Message);

        Assert.Equal(
            manager.Created.AsEnumerable().Reverse(),
            manager.Destroyed);

        Assert.Equal(0, manager.ExistingCount);
    }

    [Fact]
    public void Dispose_WhenOneMeshCannotBeReleased_ContinuesAndCanRetry()
    {
        var manager = new RecordingMeshManager();

        var resource = new ModelResourceUploader()
            .Upload(CreateModel(), manager);

        var failedHandle = manager.Created[0];

        manager.FailNextDestroy(failedHandle);

        var exception = Assert.Throws<AggregateException>(
            resource.Dispose);

        Assert.Single(exception.InnerExceptions);
        Assert.Equal(3, manager.DestroyAttempts.Count);
        Assert.Equal(1, manager.ExistingCount);

        // Повторный Dispose должен освободить оставшийся ресурс.
        resource.Dispose();

        Assert.Equal(4, manager.DestroyAttempts.Count);
        Assert.Equal(0, manager.ExistingCount);
    }

    private static ModelData CreateModel()
    {
        var meshes = new[]
        {
            new ModelMeshData(new[]
            {
                new ModelPrimitiveData(CreateGeometry(0)),
                new ModelPrimitiveData(CreateGeometry(1))
            }),

            new ModelMeshData(new[]
            {
                new ModelPrimitiveData(CreateGeometry(2))
            })
        };

        var nodes = new[]
        {
            new ModelNodeData(meshIndex: 0),
            new ModelNodeData(meshIndex: 1)
        };

        return new ModelData(
            scenes: Array.Empty<ModelSceneData>(),
            nodes: nodes,
            meshes: meshes,
            materials: Array.Empty<ModelMaterialData>());
    }

    private static MeshData CreateGeometry(float offset)
    {
        var vertices = new[]
        {
            new Vertex3D(
                new Vector3(offset, 0, 0),
                Vector3.UnitZ,
                Vector2.Zero),

            new Vertex3D(
                new Vector3(offset + 1, 0, 0),
                Vector3.UnitZ,
                Vector2.Zero),

            new Vertex3D(
                new Vector3(offset, 1, 0),
                Vector3.UnitZ,
                Vector2.Zero)
        };

        return new MeshData(
            vertices,
            new uint[] { 0, 1, 2 });
    }

    private sealed class RecordingMeshManager : IMeshManager
    {
        private uint _nextHandle = 1;

        private readonly HashSet<MeshHandle> _existing = new();
        private readonly HashSet<MeshHandle> _failNextDestroy = new();

        public List<MeshHandle> Created { get; } = new();

        public List<MeshHandle> Destroyed { get; } = new();

        public List<MeshHandle> DestroyAttempts { get; } = new();

        public int ExistingCount => _existing.Count;

        public int CreateCallCount { get; private set; }

        public int ThrowOnCreateCall { get; init; }

        public MeshHandle Create(
            MeshData mesh,
            GraphicsBufferUsage usage = GraphicsBufferUsage.Static)
        {
            CreateCallCount++;

            if (CreateCallCount == ThrowOnCreateCall)
            {
                throw new InvalidOperationException(
                    "Simulated mesh creation failure.");
            }

            var handle = new MeshHandle(_nextHandle++);

            _existing.Add(handle);
            Created.Add(handle);

            return handle;
        }

        public bool Exists(MeshHandle mesh)
        {
            return _existing.Contains(mesh);
        }

        public MeshDescription GetDescription(MeshHandle mesh)
        {
            throw new NotSupportedException();
        }

        public void Destroy(MeshHandle mesh)
        {
            DestroyAttempts.Add(mesh);

            if (_failNextDestroy.Remove(mesh))
            {
                throw new InvalidOperationException(
                    "Simulated mesh destruction failure.");
            }

            if (_existing.Remove(mesh))
            {
                Destroyed.Add(mesh);
            }
        }

        public void FailNextDestroy(MeshHandle mesh)
        {
            _failNextDestroy.Add(mesh);
        }
    }
}
