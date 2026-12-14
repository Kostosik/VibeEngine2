using CoreVector3 = Engine.Core.Math.Vector3;
using CoreVector4 = Engine.Core.Math.Vector4;
using GltfAlphaMode = SharpGLTF.Schema2.AlphaMode;
using SharpGLTF.Schema2;

namespace Engine.Graphics3D.Models.Import;

internal static class GltfMaterialConverter
{
    public static ModelMaterialData[] Convert(ModelRoot source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var result = new ModelMaterialData[source.LogicalMaterials.Count];

        for (var i = 0; i < result.Length; i++)
        {
            result[i] = ConvertMaterial(source.LogicalMaterials[i]);
        }

        return result;
    }

    private static ModelMaterialData ConvertMaterial(Material source)
    {
        var baseColor = source.FindChannel("BaseColor");
        var metallicRoughness = source.FindChannel("MetallicRoughness");
        var normal = source.FindChannel("Normal");
        var occlusion = source.FindChannel("Occlusion");
        var emissive = source.FindChannel("Emissive");

        var baseColorFactor = baseColor?.Color ?? System.Numerics.Vector4.One;
        var emissiveFactor = emissive?.Color ?? System.Numerics.Vector4.Zero;

        var metallicFactor =
            metallicRoughness?.GetFactor("MetallicFactor") ?? 1f;

        var roughnessFactor =
            metallicRoughness?.GetFactor("RoughnessFactor") ?? 1f;

        return new ModelMaterialData(
            name: source.Name,

            baseColorFactor: new CoreVector4(
                baseColorFactor.X,
                baseColorFactor.Y,
                baseColorFactor.Z,
                baseColorFactor.W),

            metallicFactor: metallicFactor,
            roughnessFactor: roughnessFactor,

            emissiveFactor: new CoreVector3(
                emissiveFactor.X,
                emissiveFactor.Y,
                emissiveFactor.Z),

            alphaMode: ConvertAlphaMode(source.Alpha),
            alphaCutoff: source.AlphaCutoff,
            doubleSided: source.DoubleSided,

            baseColorTexture: ConvertTextureInfo(baseColor),
            metallicRoughnessTexture: ConvertTextureInfo(metallicRoughness),
            normalTexture: ConvertNormalTexture(normal),
            occlusionTexture: ConvertOcclusionTexture(occlusion),
            emissiveTexture: ConvertTextureInfo(emissive));
    }

    private static ModelAlphaMode ConvertAlphaMode(GltfAlphaMode mode)
    {
        return mode switch
        {
            GltfAlphaMode.OPAQUE => ModelAlphaMode.Opaque,
            GltfAlphaMode.MASK => ModelAlphaMode.Mask,
            GltfAlphaMode.BLEND => ModelAlphaMode.Blend,

            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }

    private static ModelTextureInfoData? ConvertTextureInfo(
        MaterialChannel? channel)
    {
        if (channel is not { } value ||
            value.Texture is not { } texture)
        {
            return null;
        }

        return new ModelTextureInfoData(
            texture.LogicalIndex,
            value.TextureCoordinate);
    }

    private static ModelNormalTextureInfoData? ConvertNormalTexture(
        MaterialChannel? channel)
    {
        if (channel is not { } value ||
            value.Texture is not { } texture)
        {
            return null;
        }

        return new ModelNormalTextureInfoData(
            texture.LogicalIndex,
            value.TextureCoordinate,
            value.GetFactor("NormalScale"));
    }

    private static ModelOcclusionTextureInfoData? ConvertOcclusionTexture(
        MaterialChannel? channel)
    {
        if (channel is not { } value ||
            value.Texture is not { } texture)
        {
            return null;
        }

        return new ModelOcclusionTextureInfoData(
            texture.LogicalIndex,
            value.TextureCoordinate,
            value.GetFactor("OcclusionStrength"));
    }
}