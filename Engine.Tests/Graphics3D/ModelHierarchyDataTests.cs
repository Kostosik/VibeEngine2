using Engine.Core.Math;
using Engine.Graphics3D.Models;
using Engine.Transform;

namespace Engine.Tests.Graphics3D;

public sealed class ModelNodeDataTests
{
    [Fact]
    public void Constructor_UsesIdentityTransformByDefault()
    {
        var node = new ModelNodeData();

        Assert.Equal(Vector3.Zero, node.LocalTransform.Position);
        Assert.Equal(Quaternion.Identity, node.LocalTransform.Rotation);
        Assert.Equal(Vector3.One, node.LocalTransform.Scale);
        Assert.Null(node.MeshIndex);
        Assert.Equal(0, node.ChildCount);
    }

    [Fact]
    public void Constructor_StoresProvidedValues()
    {
        var transform = new Transform3D(new Vector3(1, 2, 3))
        {
            Rotation = Quaternion.Identity,
            Scale = new Vector3(2, 2, 2)
        };

        int[] children = [1, 2];

        var node = new ModelNodeData(
            name: "Root",
            localTransform: transform,
            meshIndex: 3,
            children: children);

        Assert.Equal("Root", node.Name);
        Assert.Equal(transform.Position, node.LocalTransform.Position);
        Assert.Equal(transform.Scale, node.LocalTransform.Scale);
        Assert.Equal(3, node.MeshIndex);
        Assert.Equal(children, node.Children.ToArray());
    }

    [Fact]
    public void Constructor_NormalizesRotation()
    {
        var transform = new Transform3D(Vector3.Zero)
        {
            Rotation = new Quaternion(0, 2, 0, 2)
        };

        var node = new ModelNodeData(localTransform: transform);

        Assert.Equal(
            1f,
            node.LocalTransform.Rotation.Length(),
            5);
    }

    [Fact]
    public void Constructor_CopiesChildren()
    {
        int[] children = [1, 2];

        var node = new ModelNodeData(children: children);

        children[0] = 10;

        Assert.Equal(
            new[] { 1, 2 },
            node.Children.ToArray());
    }

    [Fact]
    public void Constructor_RejectsNegativeMeshIndex()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelNodeData(meshIndex: -1));
    }

    [Fact]
    public void Constructor_RejectsNegativeChildIndex()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelNodeData(children: new[] { -1 }));
    }

    [Fact]
    public void Constructor_RejectsDuplicateChildren()
    {
        Assert.Throws<ArgumentException>(() =>
            new ModelNodeData(children: new[] { 1, 1 }));
    }

    [Fact]
    public void Constructor_RejectsNonFiniteTransform()
    {
        var transform = new Transform3D(
            new Vector3(float.NaN, 0, 0));

        Assert.Throws<ArgumentException>(() =>
            new ModelNodeData(localTransform: transform));
    }

    [Fact]
    public void Constructor_RejectsZeroRotation()
    {
        var transform = new Transform3D(Vector3.Zero)
        {
            Rotation = new Quaternion(0, 0, 0, 0)
        };

        Assert.Throws<ArgumentException>(() =>
            new ModelNodeData(localTransform: transform));
    }
}

public sealed class ModelSceneDataTests
{
    [Fact]
    public void Constructor_StoresProvidedValues()
    {
        int[] roots = [0, 2];

        var scene = new ModelSceneData(
            name: "MainScene",
            rootNodeIndices: roots);

        Assert.Equal("MainScene", scene.Name);
        Assert.Equal(2, scene.RootNodeCount);
        Assert.Equal(roots, scene.RootNodeIndices.ToArray());
    }

    [Fact]
    public void Constructor_AllowsEmptyRootNodes()
    {
        var scene = new ModelSceneData("Empty");

        Assert.Equal(0, scene.RootNodeCount);
    }

    [Fact]
    public void Constructor_CopiesRootNodeIndices()
    {
        int[] roots = [0, 1];

        var scene = new ModelSceneData(
            rootNodeIndices: roots);

        roots[0] = 10;

        Assert.Equal(
            new[] { 0, 1 },
            scene.RootNodeIndices.ToArray());
    }

    [Fact]
    public void Constructor_RejectsNegativeRootNodeIndex()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelSceneData(
                rootNodeIndices: new[] { -1 }));
    }

    [Fact]
    public void Constructor_RejectsDuplicateRootNodes()
    {
        Assert.Throws<ArgumentException>(() =>
            new ModelSceneData(
                rootNodeIndices: new[] { 0, 0 }));
    }
}