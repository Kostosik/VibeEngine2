using SharpGLTF.Schema2;

namespace Engine.Graphics3D.Models.Import;

internal static class GltfTextureConverter
{
    public static ModelTextureData[] Convert(ModelRoot source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var result = new ModelTextureData[
            source.LogicalTextures.Count];

        for (var i = 0; i < result.Length; i++)
        {
            result[i] = ConvertTexture(source.LogicalTextures[i]);
        }

        return result;
    }

    private static ModelTextureData ConvertTexture(Texture source)
    {
        var image = source.PrimaryImage;

        if (image is null)
        {
            throw new InvalidDataException(
                $"Texture {source.LogicalIndex} has no primary image.");
        }

        if (source.FallbackImage is not null)
        {
            throw new NotSupportedException(
                $"Texture {source.LogicalIndex} has a fallback image, " +
                "which ModelTextureData cannot represent.");
        }

        return new ModelTextureData(
            imageIndex: image.LogicalIndex,
            samplerIndex: source.Sampler?.LogicalIndex,
            name: source.Name);
    }
}