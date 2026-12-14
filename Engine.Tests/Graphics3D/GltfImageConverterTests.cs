using Engine.Graphics3D.Models.Import;
using SharpGLTF.Schema2;

namespace Engine.Tests.Graphics3D;

public sealed class GltfImageConverterTests
{
    private const string PngDataUri =
        "data:image/png;base64," +
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p6sAAAAASUVORK5CYII=";

    [Fact]
    public void Convert_PreservesImageDataAndLogicalOrder()
    {
        var source = LoadModel(
            $$"""
            {
                "asset": {
                    "version": "2.0"
                },
                "images": [
                    {
                        "name": "Albedo",
                        "uri": "{{PngDataUri}}"
                    },
                    {
                        "name": "Normal",
                        "uri": "{{PngDataUri}}"
                    }
                ]
            }
            """);

        var images = GltfImageConverter.Convert(source);
        var expectedBytes = Convert.FromBase64String(
            PngDataUri.Split(',')[1]);

        Assert.Equal(2, images.Length);

        Assert.Equal("Albedo", images[0].Name);
        Assert.Equal("Normal", images[1].Name);

        foreach (var image in images)
        {
            Assert.Equal("image/png", image.MimeType);
            Assert.Equal(
                expectedBytes,
                image.EncodedData.ToArray());
        }
    }

    [Fact]
    public void Convert_ReturnsEmptyArrayWhenSourceHasNoImages()
    {
        var source = LoadModel(
            """
            {
                "asset": {
                    "version": "2.0"
                }
            }
            """);

        var images = GltfImageConverter.Convert(source);

        Assert.Empty(images);
    }

    private static ModelRoot LoadModel(string json)
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            $"{Guid.NewGuid():N}.gltf");

        try
        {
            File.WriteAllText(path, json);
            return ModelRoot.Load(path);
        }
        finally
        {
            File.Delete(path);
        }
    }
}