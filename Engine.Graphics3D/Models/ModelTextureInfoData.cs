namespace Engine.Graphics3D.Models;

public class ModelTextureInfoData
{
    public int TextureIndex { get; }
    public int TexCoord { get; }

    public ModelTextureInfoData(int textureIndex, int texCoord = 0)
    {
        if (textureIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(textureIndex));

        if (texCoord < 0)
            throw new ArgumentOutOfRangeException(nameof(texCoord));

        TextureIndex = textureIndex;
        TexCoord = texCoord;
    }
}