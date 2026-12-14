using Engine.Core.Math;
using Engine.Graphics.Rendering;
using Engine.Graphics.Resources;

public static class MaterialPbrShaderBindings
{
    public static void Apply(
        MaterialPbrData material,
        IShaderParameterWriter parameters,
        IShaderResourceBinder resources)
    {
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(resources);

        parameters.SetVector3(
            "uBaseColorFactor",
            new Vector3(
                material.BaseColorFactor.R,
                material.BaseColorFactor.G,
                material.BaseColorFactor.B));

        parameters.SetFloat(
            "uBaseColorAlpha",
            material.BaseColorFactor.A);

        parameters.SetFloat(
            "uMetallicFactor",
            material.MetallicFactor);

        parameters.SetFloat(
            "uRoughnessFactor",
            material.RoughnessFactor);

        parameters.SetVector3(
            "uEmissiveFactor",
            material.EmissiveFactor);

        parameters.SetInt32(
            "uAlphaMode",
            (int)material.AlphaMode);

        parameters.SetFloat(
            "uAlphaCutoff",
            material.AlphaCutoff);

        parameters.SetInt32(
            "uDoubleSided",
            material.DoubleSided ? 1 : 0);

        parameters.SetFloat(
            "uNormalScale",
            material.NormalScale);

        parameters.SetFloat(
            "uOcclusionStrength",
            material.OcclusionStrength);

        BindTexture(
            "uBaseColorTexture",
            "uHasBaseColorTexture",
            material.BaseColorTexture,
            parameters,
            resources);

        BindTexture(
            "uMetallicRoughnessTexture",
            "uHasMetallicRoughnessTexture",
            material.MetallicRoughnessTexture,
            parameters,
            resources);

        BindTexture(
            "uNormalTexture",
            "uHasNormalTexture",
            material.NormalTexture,
            parameters,
            resources);

        BindTexture(
            "uOcclusionTexture",
            "uHasOcclusionTexture",
            material.OcclusionTexture,
            parameters,
            resources);

        BindTexture(
            "uEmissiveTexture",
            "uHasEmissiveTexture",
            material.EmissiveTexture,
            parameters,
            resources);
    }

    private static void BindTexture(
        string textureName,
        string presenceName,
        TextureHandle? texture,
        IShaderParameterWriter parameters,
        IShaderResourceBinder resources)
    {
        var hasTexture = texture is { IsValid: true };

        parameters.SetInt32(
            presenceName,
            hasTexture ? 1 : 0);

        if (hasTexture)
        {
            resources.SetTexture(
                textureName,
                texture!.Value);
        }
    }
}