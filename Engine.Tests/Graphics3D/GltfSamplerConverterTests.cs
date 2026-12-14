using Engine.Graphics.Resources;
using Engine.Graphics3D.Models.Import;
using SharpGLTF.Schema2;
using EngineTextureWrapMode =
    Engine.Graphics.Resources.TextureWrapMode;
namespace Engine.Tests.Graphics3D;

public sealed class GltfSamplerConverterTests
{
    [Fact]
    public void Convert_PreservesFilterAndWrapModes()
    {
        var source = LoadModel(
            """
            {
                "asset": {
                    "version": "2.0"
                },
                "samplers": [
                    {
                        "minFilter": 9728,
                        "magFilter": 9728,
                        "wrapS": 33071,
                        "wrapT": 10497
                    },
                    {
                        "minFilter": 9729,
                        "magFilter": 9729,
                        "wrapS": 33648,
                        "wrapT": 33071
                    },
                    {
                        "minFilter": 9984,
                        "magFilter": 9728,
                        "wrapS": 10497,
                        "wrapT": 33648
                    },
                    {
                        "minFilter": 9985,
                        "magFilter": 9729,
                        "wrapS": 33071,
                        "wrapT": 33648
                    },
                    {
                        "minFilter": 9986,
                        "magFilter": 9728,
                        "wrapS": 33648,
                        "wrapT": 10497
                    },
                    {
                        "minFilter": 9987,
                        "magFilter": 9729,
                        "wrapS": 10497,
                        "wrapT": 33071
                    }
                ]
            }
            """);

        var samplers = GltfSamplerConverter.Convert(source);

        Assert.Equal(6, samplers.Length);

        Assert.Equal(
            new[]
            {
                TextureFilter.Nearest,
                TextureFilter.Linear,
                TextureFilter.NearestMipmapNearest,
                TextureFilter.LinearMipmapNearest,
                TextureFilter.NearestMipmapLinear,
                TextureFilter.LinearMipmapLinear
            },
            samplers.Select(x => x.MinificationFilter!.Value));

        Assert.Equal(
            new[]
            {
                TextureFilter.Nearest,
                TextureFilter.Linear,
                TextureFilter.Nearest,
                TextureFilter.Linear,
                TextureFilter.Nearest,
                TextureFilter.Linear
            },
            samplers.Select(x => x.MagnificationFilter!.Value));

        Assert.Equal(
            new[]
            {
                EngineTextureWrapMode.ClampToEdge,
                EngineTextureWrapMode.MirroredRepeat,
                EngineTextureWrapMode.Repeat,
                EngineTextureWrapMode.ClampToEdge,
                EngineTextureWrapMode.MirroredRepeat,
                EngineTextureWrapMode.Repeat
            },
            samplers.Select(x => x.WrapS));

        Assert.Equal(
            new[]
            {
                EngineTextureWrapMode.Repeat,
                EngineTextureWrapMode.ClampToEdge,
                EngineTextureWrapMode.MirroredRepeat,
                EngineTextureWrapMode.MirroredRepeat,
                EngineTextureWrapMode.Repeat,
                EngineTextureWrapMode.ClampToEdge
            },
            samplers.Select(x => x.WrapT));
    }

    [Fact]
    public void Convert_UsesDefaultsForUnspecifiedSettings()
    {
        var source = LoadModel(
            """
            {
                "asset": {
                    "version": "2.0"
                },
                "samplers": [
                    {}
                ]
            }
            """);

        var samplers = GltfSamplerConverter.Convert(source);

        var sampler = Assert.Single(samplers);

        Assert.Null(sampler.MinificationFilter);
        Assert.Null(sampler.MagnificationFilter);
        Assert.Equal(EngineTextureWrapMode.Repeat, sampler.WrapS);
        Assert.Equal(EngineTextureWrapMode.Repeat, sampler.WrapT);
    }

    [Fact]
    public void Convert_ReturnsEmptyArrayWhenSourceHasNoSamplers()
    {
        var source = LoadModel(
            """
            {
                "asset": {
                    "version": "2.0"
                }
            }
            """);

        var samplers = GltfSamplerConverter.Convert(source);

        Assert.Empty(samplers);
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