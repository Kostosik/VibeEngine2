using Engine.Core.Math;
using Engine.Graphics3D;
using Engine.Graphics3D.Models;

namespace Engine.Tests.Graphics3D;

public sealed class ModelDataTests
{
    private static ModelMeshData CreateMesh(int? materialIndex = null)
    {
        var vertices = new[]
        {
            new Vertex3D(
                new Vector3(0, 0, 0),
                Vector3.UnitZ,
                Vector2.Zero),

            new Vertex3D(
                new Vector3(1, 0, 0),
                Vector3.UnitZ,
                Vector2.Zero),

            new Vertex3D(
                new Vector3(0, 1, 0),
                Vector3.UnitZ,
                Vector2.Zero)
        };

        var geometry = new MeshData(
            vertices,
            new uint[] { 0, 1, 2 });

        return new ModelMeshData(
            new[]
            {
                new ModelPrimitiveData(
                    geometry,
                    materialIndex)
            });
    }

    [Fact]
    public void Constructor_StoresDataAndCopiesInputArrays()
    {
        var scene = new ModelSceneData(
            "Main",
            new[] { 0 });

        var node = new ModelNodeData(
            name: "Root",
            meshIndex: 0);

        var mesh = CreateMesh(0);
        var material = new ModelMaterialData(name: "Default");

        var scenes = new[] { scene };
        var nodes = new[] { node };
        var meshes = new[] { mesh };
        var materials = new[] { material };

        var model = new ModelData(
            scenes,
            nodes,
            meshes,
            materials,
            defaultSceneIndex: 0);

        scenes[0] = new ModelSceneData("Changed");
        nodes[0] = new ModelNodeData();
        meshes[0] = CreateMesh();
        materials[0] = new ModelMaterialData(name: "Changed");

        Assert.Equal(1, model.SceneCount);
        Assert.Equal(1, model.NodeCount);
        Assert.Equal(1, model.MeshCount);
        Assert.Equal(1, model.MaterialCount);
        Assert.Equal(0, model.DefaultSceneIndex);

        Assert.Same(scene, model.Scenes.Span[0]);
        Assert.Same(node, model.Nodes.Span[0]);
        Assert.Same(mesh, model.Meshes.Span[0]);
        Assert.Same(material, model.Materials.Span[0]);
    }

    [Fact]
    public void Constructor_AllowsModelWithoutScenes()
    {
        var model = new ModelData(
            Array.Empty<ModelSceneData>(),
            new[] { new ModelNodeData(name: "Standalone") },
            Array.Empty<ModelMeshData>(),
            Array.Empty<ModelMaterialData>());

        Assert.Equal(0, model.SceneCount);
        Assert.Equal(1, model.NodeCount);
        Assert.Null(model.DefaultSceneIndex);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void Constructor_RejectsInvalidDefaultSceneIndex(int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelData(
                new[] { new ModelSceneData("Main") },
                Array.Empty<ModelNodeData>(),
                Array.Empty<ModelMeshData>(),
                Array.Empty<ModelMaterialData>(),
                index));
    }

    [Fact]
    public void Constructor_AllowsDifferentScenesToShareRootNodes()
    {
        var scenes = new[]
        {
            new ModelSceneData("First", new[] { 0 }),
            new ModelSceneData("Second", new[] { 0 })
        };

        var model = new ModelData(
            scenes,
            new[] { new ModelNodeData(name: "SharedRoot") },
            Array.Empty<ModelMeshData>(),
            Array.Empty<ModelMaterialData>());

        Assert.Equal(2, model.SceneCount);
    }

    [Fact]
    public void Constructor_RejectsMissingMeshReference()
    {
        Assert.Throws<ArgumentException>(() =>
            new ModelData(
                Array.Empty<ModelSceneData>(),
                new[] { new ModelNodeData(meshIndex: 1) },
                new[] { CreateMesh() },
                Array.Empty<ModelMaterialData>()));
    }

    [Fact]
    public void Constructor_RejectsMissingChildNode()
    {
        Assert.Throws<ArgumentException>(() =>
            new ModelData(
                Array.Empty<ModelSceneData>(),
                new[]
                {
                    new ModelNodeData(children: new[] { 1 })
                },
                Array.Empty<ModelMeshData>(),
                Array.Empty<ModelMaterialData>()));
    }

    [Fact]
    public void Constructor_RejectsMissingSceneRoot()
    {
        Assert.Throws<ArgumentException>(() =>
            new ModelData(
                new[]
                {
                    new ModelSceneData(
                        rootNodeIndices: new[] { 1 })
                },
                new[] { new ModelNodeData() },
                Array.Empty<ModelMeshData>(),
                Array.Empty<ModelMaterialData>()));
    }

    [Fact]
    public void Constructor_RejectsMissingMaterialReference()
    {
        Assert.Throws<ArgumentException>(() =>
            new ModelData(
                Array.Empty<ModelSceneData>(),
                Array.Empty<ModelNodeData>(),
                new[] { CreateMesh(materialIndex: 0) },
                Array.Empty<ModelMaterialData>()));
    }

    [Fact]
    public void Constructor_RejectsNodeWithMultipleParents()
    {
        var nodes = new[]
        {
            new ModelNodeData(children: new[] { 2 }),
            new ModelNodeData(children: new[] { 2 }),
            new ModelNodeData()
        };

        var scene = new ModelSceneData(
            rootNodeIndices: new[] { 0, 1 });

        Assert.Throws<ArgumentException>(() =>
            new ModelData(
                new[] { scene },
                nodes,
                Array.Empty<ModelMeshData>(),
                Array.Empty<ModelMaterialData>()));
    }

    [Fact]
    public void Constructor_RejectsCyclicHierarchy()
    {
        var nodes = new[]
        {
            new ModelNodeData(children: new[] { 1 }),
            new ModelNodeData(children: new[] { 0 })
        };

        Assert.Throws<ArgumentException>(() =>
            new ModelData(
                Array.Empty<ModelSceneData>(),
                nodes,
                Array.Empty<ModelMeshData>(),
                Array.Empty<ModelMaterialData>()));
    }

    [Fact]
    public void Constructor_RejectsSceneRootWithParent()
    {
        var nodes = new[]
        {
            new ModelNodeData(children: new[] { 1 }),
            new ModelNodeData()
        };

        var scene = new ModelSceneData(
            rootNodeIndices: new[] { 1 });

        Assert.Throws<ArgumentException>(() =>
            new ModelData(
                new[] { scene },
                nodes,
                Array.Empty<ModelMeshData>(),
                Array.Empty<ModelMaterialData>()));
    }
}