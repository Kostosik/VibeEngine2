using SharpGLTF.Schema2;

namespace Engine.Graphics3D.Models.Import;

internal static class GltfModelConverter
{
    public static ModelData Convert(ModelRoot source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var nodeSceneData =
            GltfNodeSceneConverter.Convert(source);

        var meshes = new ModelMeshData[
            source.LogicalMeshes.Count];

        for (var i = 0; i < meshes.Length; i++)
        {
            meshes[i] = GltfMeshConverter.Convert(
                source.LogicalMeshes[i]);
        }

        var materials =
            GltfMaterialConverter.Convert(source);

        var images =
            GltfImageConverter.Convert(source);

        var samplers =
            GltfSamplerConverter.Convert(source);

        var textures =
            GltfTextureConverter.Convert(source);

        return new ModelData(
            scenes: nodeSceneData.Scenes,
            nodes: nodeSceneData.Nodes,
            meshes: meshes,
            materials: materials,
            images: images,
            samplers: samplers,
            textures: textures,
            defaultSceneIndex: nodeSceneData.DefaultSceneIndex);
    }
}