using Engine.Graphics3D.Models.Import;
using SharpGLTF.Schema2;

namespace Engine.Tests.Graphics3D;

public sealed class GltfTextureConverterTests
{
    private const string PngDataUri =
        "data:image/png;base64," +
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p6sAAAAASUVORK5CYII=";

    [Fact]
    public void Convert_PreservesImageAndSamplerReferences()
    {
        var source = LoadModel(
            $$"""
            {
                "asset": {
                    "version": "2.0"
                },
                "images": [
                    {
                        "uri": "{{PngDataUri}}"
                    },
                    {
                        "uri": "{{PngDataUri}}"
                    }
                ],
                "samplers": [
                    {
                        "magFilter": 9728
                    }
                ],
                "textures": [
                    {
                        "name": "Albedo",
                        "source": 1,
                        "sampler": 0
                    },
                    {
                        "name": "Normal",
                        "source": 0
                    }
                ]
            }
            """);

        var textures = GltfTextureConverter.Convert(source);

        Assert.Equal(2, textures.Length);

        Assert.Equal("Albedo", textures[0].Name);
        Assert.Equal(1, textures[0].ImageIndex);
        Assert.Equal(0, textures[0].SamplerIndex);

        Assert.Equal("Normal", textures[1].Name);
        Assert.Equal(0, textures[1].ImageIndex);
        Assert.Null(textures[1].SamplerIndex);
    }

    [Fact]
    public void Convert_ReturnsEmptyArrayWhenSourceHasNoTextures()
    {
        var source = LoadModel(
            """
            {
                "asset": {
                    "version": "2.0"
                }
            }
            """);

        var textures = GltfTextureConverter.Convert(source);

        Assert.Empty(textures);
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