using SharpGLTF.Schema2;

namespace Engine.Graphics3D.Models.Import;

internal static class GltfImageConverter
{
    public static ModelImageData[] Convert(ModelRoot source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var result = new ModelImageData[source.LogicalImages.Count];

        for (var i = 0; i < result.Length; i++)
        {
            result[i] = ConvertImage(source.LogicalImages[i]);
        }

        return result;
    }

    private static ModelImageData ConvertImage(Image source)
    {
        var content = source.Content;

        if (content.IsEmpty)
        {
            throw new InvalidDataException(
                $"Image {source.LogicalIndex} has no encoded content.");
        }

        return new ModelImageData(
            content.Content.Span,
            name: source.Name,
            mimeType: content.MimeType);
    }
}