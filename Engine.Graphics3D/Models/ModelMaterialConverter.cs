using Engine.Graphics.Resources;

namespace Engine.Graphics3D.Models;

public sealed class ModelMaterialConverter
{
    public Material3D[] ConvertAll(ModelResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);

        var sourceMaterials = resource.Data.Materials.Span;
        var result = new Material3D[sourceMaterials.Length];

        for (var i = 0; i < sourceMaterials.Length; i++)
        {
            result[i] = ConvertMaterial(sourceMaterials[i], resource);
        }

        return result;
    }

    private static Material3D ConvertMaterial(
        ModelMaterialData source,
        ModelResource resource)
    {
        var pbr = new MaterialPbrData(
            name: source.Name,

            baseColorFactor: new MaterialColor(
                source.BaseColorFactor.X,
                source.BaseColorFactor.Y,
                source.BaseColorFactor.Z,
                source.BaseColorFactor.W),

            metallicFactor: source.MetallicFactor,
            roughnessFactor: source.RoughnessFactor,
            emissiveFactor: source.EmissiveFactor,

            alphaMode: ConvertAlphaMode(source.AlphaMode),
            alphaCutoff: source.AlphaCutoff,
            doubleSided: source.DoubleSided,

            baseColorTexture: ResolveTexture(
                source.BaseColorTexture,
                TextureColorSpace.Srgb,
                resource),

            metallicRoughnessTexture: ResolveTexture(
                source.MetallicRoughnessTexture,
                TextureColorSpace.Linear,
                resource),

            normalTexture: ResolveTexture(
                source.NormalTexture,
                TextureColorSpace.Linear,
                resource),

            occlusionTexture: ResolveTexture(
                source.OcclusionTexture,
                TextureColorSpace.Linear,
                resource),

            emissiveTexture: ResolveTexture(
                source.EmissiveTexture,
                TextureColorSpace.Srgb,
                resource),

            normalScale: source.NormalTexture?.Scale ?? 1f,
            occlusionStrength: source.OcclusionTexture?.Strength ?? 1f);

        return new Material3D(pbr);
    }

    private static TextureHandle? ResolveTexture(
        ModelTextureInfoData? info,
        TextureColorSpace colorSpace,
        ModelResource resource)
    {
        if (info is null)
            return null;

        // Текущий Vertex3D предоставляет только UV0.
        if (info.TexCoord != 0)
        {
            throw new NotSupportedException(
                $"Texture coordinate set TEXCOORD_{info.TexCoord} " +
                "is not supported by the current 3D vertex format.");
        }

        return resource.GetTexture(
            info.TextureIndex,
            colorSpace);
    }

    private static MaterialAlphaMode ConvertAlphaMode(
        ModelAlphaMode mode)
    {
        return mode switch
        {
            ModelAlphaMode.Opaque => MaterialAlphaMode.Opaque,
            ModelAlphaMode.Mask => MaterialAlphaMode.Mask,
            ModelAlphaMode.Blend => MaterialAlphaMode.Blend,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }
}