namespace Engine.Graphics3D.Models;

public sealed class ModelTextureData
{
    public string? Name { get; }

    public int ImageIndex { get; }

    public int? SamplerIndex { get; }

    public ModelTextureData(
        int imageIndex,
        int? samplerIndex = null,
        string? name = null)
    {
        if (imageIndex < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(imageIndex));
        }

        if (samplerIndex is < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(samplerIndex));
        }

        Name = name;
        ImageIndex = imageIndex;
        SamplerIndex = samplerIndex;
    }
}