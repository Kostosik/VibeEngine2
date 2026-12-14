using System.Text.Json;
using Engine.Graphics3D.Models.Import;
using SharpGLTF.Schema2;

namespace Engine.Tests.Graphics3D;

public sealed class GltfNodeSceneConverterTests
{
    [Fact]
    public void Convert_PreservesHierarchyScenesAndTransforms()
    {
        var model = LoadModel(
            """
            {
                "asset": {
                    "version": "2.0"
                },
                "scene": 0,
                "scenes": [
                    {
                        "name": "Main",
                        "nodes": [0]
                    },
                    {
                        "name": "Alternative",
                        "nodes": [0, 2]
                    }
                ],
                "nodes": [
                    {
                        "name": "Root",
                        "translation": [1, 2, 3],
                        "rotation": [0, 0, 0, 1],
                        "scale": [2, 3, 4],
                        "children": [1]
                    },
                    {
                        "name": "Child",
                        "translation": [4, 5, 6]
                    },
                    {
                        "name": "Extra"
                    }
                ]
            }
            """);

        var result = GltfNodeSceneConverter.Convert(model);

        // Nodes

        Assert.Equal(3, result.Nodes.Length);

        var root = result.Nodes[0];

        Assert.Equal("Root", root.Name);
        Assert.Equal(new[] { 1 }, root.Children.ToArray());

        Assert.Equal(1f, root.LocalTransform.Position.X);
        Assert.Equal(2f, root.LocalTransform.Position.Y);
        Assert.Equal(3f, root.LocalTransform.Position.Z);

        Assert.Equal(2f, root.LocalTransform.Scale.X);
        Assert.Equal(3f, root.LocalTransform.Scale.Y);
        Assert.Equal(4f, root.LocalTransform.Scale.Z);

        var child = result.Nodes[1];

        Assert.Equal("Child", child.Name);
        Assert.Equal(4f, child.LocalTransform.Position.X);
        Assert.Equal(5f, child.LocalTransform.Position.Y);
        Assert.Equal(6f, child.LocalTransform.Position.Z);

        Assert.Equal("Extra", result.Nodes[2].Name);

        // Scenes

        Assert.Equal(2, result.Scenes.Length);

        Assert.Equal("Main", result.Scenes[0].Name);
        Assert.Equal(
            new[] { 0 },
            result.Scenes[0].RootNodeIndices.ToArray());

        Assert.Equal("Alternative", result.Scenes[1].Name);
        Assert.Equal(
            new[] { 0, 2 },
            result.Scenes[1].RootNodeIndices.ToArray());

        // Default scene

        Assert.Equal(0, result.DefaultSceneIndex);
    }

    [Fact]
    public void Convert_PreservesMatrixTransform()
    {
        var model = LoadModel(
            """
            {
                "asset": {
                    "version": "2.0"
                },
                "scenes": [
                    {
                        "nodes": [0]
                    }
                ],
                "scene": 0,
                "nodes": [
                    {
                        "name": "MatrixNode",
                        "matrix": [
                            2, 0, 0, 0,
                            0, 3, 0, 0,
                            0, 0, 4, 0,
                            7, 8, 9, 1
                        ]
                    }
                ]
            }
            """);

        var result = GltfNodeSceneConverter.Convert(model);

        var node = Assert.Single(result.Nodes);

        Assert.Equal("MatrixNode", node.Name);

        Assert.Equal(7f, node.LocalTransform.Position.X);
        Assert.Equal(8f, node.LocalTransform.Position.Y);
        Assert.Equal(9f, node.LocalTransform.Position.Z);

        Assert.Equal(2f, node.LocalTransform.Scale.X);
        Assert.Equal(3f, node.LocalTransform.Scale.Y);
        Assert.Equal(4f, node.LocalTransform.Scale.Z);
    }

    private static ModelRoot LoadModel(string json)
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString());

        Directory.CreateDirectory(root);

        try
        {
            var filePath = Path.Combine(root, "model.gltf");

            File.WriteAllText(filePath, json);

            return ModelRoot.Load(filePath);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}