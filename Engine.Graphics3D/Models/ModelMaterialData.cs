using Engine.Core.Math;

namespace Engine.Graphics3D.Models;

public sealed class ModelMaterialData
{
    public ModelTextureInfoData? BaseColorTexture { get; }

    public ModelTextureInfoData? MetallicRoughnessTexture { get; }

    public ModelNormalTextureInfoData? NormalTexture { get; }

    public ModelOcclusionTextureInfoData? OcclusionTexture { get; }

    public ModelTextureInfoData? EmissiveTexture { get; }

    public string? Name { get; }

    public Vector4 BaseColorFactor { get; }

    public float MetallicFactor { get; }

    public float RoughnessFactor { get; }

    public Vector3 EmissiveFactor { get; }

    public ModelAlphaMode AlphaMode { get; }

    public float AlphaCutoff { get; }

    public bool DoubleSided { get; }

    public static ModelMaterialData Default { get; } = new();

    public ModelMaterialData(
        string? name = null,
        Vector4? baseColorFactor = null,
        float metallicFactor = 1f,
        float roughnessFactor = 1f,
        Vector3? emissiveFactor = null,
        ModelAlphaMode alphaMode = ModelAlphaMode.Opaque,
        float alphaCutoff = 0.5f,
        bool doubleSided = false,
        ModelTextureInfoData? baseColorTexture = null,
        ModelTextureInfoData? metallicRoughnessTexture = null,
        ModelNormalTextureInfoData? normalTexture = null,
        ModelOcclusionTextureInfoData? occlusionTexture = null,
        ModelTextureInfoData? emissiveTexture = null)
    {
        var baseColor = baseColorFactor ?? Vector4.One;
        var emissive = emissiveFactor ?? Vector3.Zero;

        ValidateColor(baseColor);
        ValidateColor(emissive);

        ValidateUnitValue(metallicFactor, nameof(metallicFactor));
        ValidateUnitValue(roughnessFactor, nameof(roughnessFactor));
        ValidateUnitValue(alphaCutoff, nameof(alphaCutoff));

        if (!Enum.IsDefined(alphaMode))
        {
            throw new ArgumentOutOfRangeException(nameof(alphaMode));
        }

        Name = name;
        BaseColorFactor = baseColor;
        MetallicFactor = metallicFactor;
        RoughnessFactor = roughnessFactor;
        EmissiveFactor = emissive;
        AlphaMode = alphaMode;
        AlphaCutoff = alphaCutoff;
        DoubleSided = doubleSided;
        BaseColorTexture = baseColorTexture;
        MetallicRoughnessTexture = metallicRoughnessTexture;
        NormalTexture = normalTexture;
        OcclusionTexture = occlusionTexture;
        EmissiveTexture = emissiveTexture;
    }

    private static void ValidateColor(Vector4 color)
    {
        if (!color.IsFinite ||
            !IsUnitRange(color.X) ||
            !IsUnitRange(color.Y) ||
            !IsUnitRange(color.Z) ||
            !IsUnitRange(color.W))
        {
            throw new ArgumentOutOfRangeException(nameof(color));
        }
    }

    private static void ValidateColor(Vector3 color)
    {
        if (!color.IsFinite ||
            !IsUnitRange(color.X) ||
            !IsUnitRange(color.Y) ||
            !IsUnitRange(color.Z))
        {
            throw new ArgumentOutOfRangeException(nameof(color));
        }
    }

    private static void ValidateUnitValue(float value, string name)
    {
        if (!IsUnitRange(value))
        {
            throw new ArgumentOutOfRangeException(name);
        }
    }

    private static bool IsUnitRange(float value)
    {
        return float.IsFinite(value) &&
               value >= 0f &&
               value <= 1f;
    }
}