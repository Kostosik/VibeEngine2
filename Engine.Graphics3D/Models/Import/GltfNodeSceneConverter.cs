using CoreQuaternion = Engine.Core.Math.Quaternion;
using CoreVector3 = Engine.Core.Math.Vector3;
using Engine.Transform;
using SharpGLTF.Schema2;

namespace Engine.Graphics3D.Models.Import;

internal static class GltfNodeSceneConverter
{
    public static (
        ModelSceneData[] Scenes,
        ModelNodeData[] Nodes,
        int? DefaultSceneIndex) Convert(ModelRoot source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var nodes = ConvertNodes(source);
        var scenes = ConvertScenes(source);

        return (
            scenes,
            nodes,
            source.DefaultScene?.LogicalIndex);
    }

    private static ModelNodeData[] ConvertNodes(ModelRoot source)
    {
        var result = new ModelNodeData[source.LogicalNodes.Count];

        for (var i = 0; i < result.Length; i++)
        {
            var sourceNode = source.LogicalNodes[i];

            var children = sourceNode.VisualChildren
                .Select(child => child.LogicalIndex)
                .ToArray();

            var meshIndex = sourceNode.Mesh?.LogicalIndex;

            result[i] = new ModelNodeData(
                name: sourceNode.Name,
                localTransform: ConvertTransform(sourceNode),
                meshIndex: meshIndex,
                children: children);
        }

        return result;
    }

    private static ModelSceneData[] ConvertScenes(ModelRoot source)
    {
        var result = new ModelSceneData[source.LogicalScenes.Count];

        for (var i = 0; i < result.Length; i++)
        {
            var sourceScene = source.LogicalScenes[i];

            var roots = sourceScene.VisualChildren
                .Select(node => node.LogicalIndex)
                .ToArray();

            result[i] = new ModelSceneData(
                name: sourceScene.Name,
                rootNodeIndices: roots);
        }

        return result;
    }

    private static Transform3D ConvertTransform(Node source)
    {
        var transform = source.LocalTransform;

        if (!transform.IsDecomposable)
        {
            throw new NotSupportedException(
                $"Node {source.LogicalIndex} has a transform " +
                "that cannot be represented by Transform3D.");
        }

        var decomposed = transform.GetDecomposed();

        return new Transform3D(
            new CoreVector3(
                decomposed.Translation.X,
                decomposed.Translation.Y,
                decomposed.Translation.Z))
        {
            Rotation = new CoreQuaternion(
                decomposed.Rotation.X,
                decomposed.Rotation.Y,
                decomposed.Rotation.Z,
                decomposed.Rotation.W),

            Scale = new CoreVector3(
                decomposed.Scale.X,
                decomposed.Scale.Y,
                decomposed.Scale.Z)
        };
    }
}