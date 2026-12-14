namespace Engine.Graphics3D.Models;

public sealed class ModelOcclusionTextureInfoData : ModelTextureInfoData
{
    public float Strength { get; }

    public ModelOcclusionTextureInfoData(
        int textureIndex,
        int texCoord = 0,
        float strength = 1f)
        : base(textureIndex, texCoord)
    {
        if (!float.IsFinite(strength) ||
            strength < 0f ||
            strength > 1f)
        {
            throw new ArgumentOutOfRangeException(nameof(strength));
        }

        Strength = strength;
    }
}