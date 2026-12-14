using EngineTextureFilter = Engine.Graphics.Resources.TextureFilter;
using EngineTextureWrapMode = Engine.Graphics.Resources.TextureWrapMode;
using GltfTextureInterpolationFilter = SharpGLTF.Schema2.TextureInterpolationFilter;
using GltfTextureMipMapFilter = SharpGLTF.Schema2.TextureMipMapFilter;
using GltfTextureWrapMode = SharpGLTF.Schema2.TextureWrapMode;
using SharpGLTF.Schema2;

namespace Engine.Graphics3D.Models.Import;

internal static class GltfSamplerConverter
{
    public static ModelSamplerData[] Convert(ModelRoot source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var result = new ModelSamplerData[
            source.LogicalTextureSamplers.Count];

        for (var i = 0; i < result.Length; i++)
        {
            result[i] = ConvertSampler(
                source.LogicalTextureSamplers[i]);
        }

        return result;
    }

    private static ModelSamplerData ConvertSampler(
        TextureSampler source)
    {
        return new ModelSamplerData(
            minificationFilter:
                ConvertMinificationFilter(source.MinFilter),
            magnificationFilter:
                ConvertMagnificationFilter(source.MagFilter),
            wrapS:
                ConvertWrapMode(source.WrapS),
            wrapT:
                ConvertWrapMode(source.WrapT));
    }

    private static EngineTextureFilter? ConvertMinificationFilter(
        GltfTextureMipMapFilter filter)
    {
        return filter switch
        {
            GltfTextureMipMapFilter.DEFAULT => null,
            GltfTextureMipMapFilter.NEAREST =>
                EngineTextureFilter.Nearest,
            GltfTextureMipMapFilter.LINEAR =>
                EngineTextureFilter.Linear,
            GltfTextureMipMapFilter.NEAREST_MIPMAP_NEAREST =>
                EngineTextureFilter.NearestMipmapNearest,
            GltfTextureMipMapFilter.LINEAR_MIPMAP_NEAREST =>
                EngineTextureFilter.LinearMipmapNearest,
            GltfTextureMipMapFilter.NEAREST_MIPMAP_LINEAR =>
                EngineTextureFilter.NearestMipmapLinear,
            GltfTextureMipMapFilter.LINEAR_MIPMAP_LINEAR =>
                EngineTextureFilter.LinearMipmapLinear,
            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        };
    }

    private static EngineTextureFilter? ConvertMagnificationFilter(
        GltfTextureInterpolationFilter filter)
    {
        return filter switch
        {
            GltfTextureInterpolationFilter.DEFAULT => null,
            GltfTextureInterpolationFilter.NEAREST =>
                EngineTextureFilter.Nearest,
            GltfTextureInterpolationFilter.LINEAR =>
                EngineTextureFilter.Linear,
            _ => throw new ArgumentOutOfRangeException(nameof(filter))
        };
    }

    private static EngineTextureWrapMode ConvertWrapMode(
        GltfTextureWrapMode mode)
    {
        return mode switch
        {
            GltfTextureWrapMode.CLAMP_TO_EDGE =>
                EngineTextureWrapMode.ClampToEdge,
            GltfTextureWrapMode.MIRRORED_REPEAT =>
                EngineTextureWrapMode.MirroredRepeat,
            GltfTextureWrapMode.REPEAT =>
                EngineTextureWrapMode.Repeat,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }
}