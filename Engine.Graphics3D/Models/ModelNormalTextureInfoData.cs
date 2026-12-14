namespace Engine.Graphics3D.Models;

public sealed class ModelNormalTextureInfoData : ModelTextureInfoData
{
    public float Scale { get; }

    public ModelNormalTextureInfoData(
        int textureIndex,
        int texCoord = 0,
        float scale = 1f)
        : base(textureIndex, texCoord)
    {
        if (!float.IsFinite(scale))
            throw new ArgumentOutOfRangeException(nameof(scale));

        Scale = scale;
    }
}