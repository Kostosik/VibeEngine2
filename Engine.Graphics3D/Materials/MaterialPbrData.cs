using Engine.Core.Math;
using Engine.Graphics.Resources;

public sealed class MaterialPbrData
{
    public string? Name { get; }

    public MaterialColor BaseColorFactor { get; }

    public float MetallicFactor { get; }

    public float RoughnessFactor { get; }

    public Vector3 EmissiveFactor { get; }

    public MaterialAlphaMode AlphaMode { get; }

    public float AlphaCutoff { get; }

    public bool DoubleSided { get; }

    public TextureHandle? BaseColorTexture { get; }

    public TextureHandle? MetallicRoughnessTexture { get; }

    public TextureHandle? NormalTexture { get; }

    public TextureHandle? OcclusionTexture { get; }

    public TextureHandle? EmissiveTexture { get; }

    public float NormalScale { get; }

    public float OcclusionStrength { get; }

    public static MaterialPbrData Default { get; } = new();

    public MaterialPbrData(
        string? name = null,
        MaterialColor? baseColorFactor = null,
        float metallicFactor = 0f,
        float roughnessFactor = 1f,
        Vector3? emissiveFactor = null,
        MaterialAlphaMode alphaMode = MaterialAlphaMode.Opaque,
        float alphaCutoff = 0.5f,
        bool doubleSided = false,
        TextureHandle? baseColorTexture = null,
        TextureHandle? metallicRoughnessTexture = null,
        TextureHandle? normalTexture = null,
        TextureHandle? occlusionTexture = null,
        TextureHandle? emissiveTexture = null,
        float normalScale = 1f,
        float occlusionStrength = 1f)
    {
        var baseColor = baseColorFactor ?? MaterialColor.White;
        var emissive = emissiveFactor ?? Vector3.Zero;

        ValidateColor(baseColor);
        ValidateColor(emissive);

        ValidateUnit(metallicFactor, nameof(metallicFactor));
        ValidateUnit(roughnessFactor, nameof(roughnessFactor));
        ValidateUnit(alphaCutoff, nameof(alphaCutoff));
        ValidateUnit(occlusionStrength, nameof(occlusionStrength));

        if (!float.IsFinite(normalScale))
            throw new ArgumentOutOfRangeException(nameof(normalScale));

        if (!Enum.IsDefined(alphaMode))
            throw new ArgumentOutOfRangeException(nameof(alphaMode));

        ValidateTexture(baseColorTexture, nameof(baseColorTexture));
        ValidateTexture(metallicRoughnessTexture, nameof(metallicRoughnessTexture));
        ValidateTexture(normalTexture, nameof(normalTexture));
        ValidateTexture(occlusionTexture, nameof(occlusionTexture));
        ValidateTexture(emissiveTexture, nameof(emissiveTexture));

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

        NormalScale = normalScale;
        OcclusionStrength = occlusionStrength;
    }

    private static void ValidateColor(MaterialColor color)
    {
        if (!color.IsFinite ||
            !IsUnit(color.R) ||
            !IsUnit(color.G) ||
            !IsUnit(color.B) ||
            !IsUnit(color.A))
        {
            throw new ArgumentOutOfRangeException(nameof(color));
        }
    }

    private static void ValidateColor(Vector3 color)
    {
        if (!color.IsFinite ||
            !IsUnit(color.X) ||
            !IsUnit(color.Y) ||
            !IsUnit(color.Z))
        {
            throw new ArgumentOutOfRangeException(nameof(color));
        }
    }

    private static void ValidateTexture(
        TextureHandle? texture,
        string name)
    {
        if (texture is { IsValid: false })
            throw new ArgumentOutOfRangeException(name);
    }

    private static void ValidateUnit(float value, string name)
    {
        if (!IsUnit(value))
            throw new ArgumentOutOfRangeException(name);
    }

    private static bool IsUnit(float value)
    {
        return float.IsFinite(value) &&
               value >= 0f &&
               value <= 1f;
    }
}