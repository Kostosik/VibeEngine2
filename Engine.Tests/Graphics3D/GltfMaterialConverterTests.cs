using Engine.Graphics3D.Models.Import;
using Engine.Graphics3D.Models;
using SharpGLTF.Schema2;

namespace Engine.Tests.Graphics3D;

public sealed class GltfMaterialConverterTests
{
    [Fact]
    public void Convert_PreservesPbrMaterialProperties()
    {
        var model = LoadModel(
            """
            {
                "asset": { "version": "2.0" },
                "materials": [
                    {
                        "name": "Stone",
                        "pbrMetallicRoughness": {
                            "baseColorFactor": [0.8, 0.6, 0.4, 0.9],
                            "metallicFactor": 0.7,
                            "roughnessFactor": 0.3
                        },
                        "emissiveFactor": [0.2, 0.1, 0.05],
                        "alphaMode": "BLEND",
                        "alphaCutoff": 0.25,
                        "doubleSided": true
                    }
                ]
            }
            """);

        var result = GltfMaterialConverter.Convert(model);

        var material = Assert.Single(result);

        Assert.Equal("Stone", material.Name);
        Assert.Equal(0.8f, material.BaseColorFactor.X);
        Assert.Equal(0.6f, material.BaseColorFactor.Y);
        Assert.Equal(0.4f, material.BaseColorFactor.Z);
        Assert.Equal(0.9f, material.BaseColorFactor.W);
        Assert.Equal(0.7f, material.MetallicFactor);
        Assert.Equal(0.3f, material.RoughnessFactor);
        Assert.Equal(0.2f, material.EmissiveFactor.X);
        Assert.Equal(0.1f, material.EmissiveFactor.Y);
        Assert.Equal(0.05f, material.EmissiveFactor.Z);
        Assert.Equal(ModelAlphaMode.Blend, material.AlphaMode);
        Assert.Equal(0.25f, material.AlphaCutoff);
        Assert.True(material.DoubleSided);
    }

    [Fact]
    public void Convert_UsesGltfDefaultsWhenMaterialPropertiesAreMissing()
    {
        var model = LoadModel(
            """
            {
                "asset": { "version": "2.0" },
                "materials": [
                    {}
                ]
            }
            """);

        var result = GltfMaterialConverter.Convert(model);

        var material = Assert.Single(result);

        Assert.Equal(
            Engine.Core.Math.Vector4.One,
            material.BaseColorFactor);

        Assert.Equal(1f, material.MetallicFactor);
        Assert.Equal(1f, material.RoughnessFactor);

        Assert.Equal(
            Engine.Core.Math.Vector3.Zero,
            material.EmissiveFactor);

        Assert.Equal(ModelAlphaMode.Opaque, material.AlphaMode);
        Assert.Equal(0.5f, material.AlphaCutoff);
        Assert.False(material.DoubleSided);
    }

    [Fact]
    public void Convert_PreservesTextureSlotsAndParameters()
    {
        const string imageUri =
            "data:image/png;base64," +
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jD9sAAAAASUVORK5CYII=";

        var json = $$"""
        {
            "asset": { "version": "2.0" },
            "images": [
                { "uri": "{{imageUri}}" }
            ],
            "textures": [
                { "source": 0 },
                { "source": 0 },
                { "source": 0 },
                { "source": 0 },
                { "source": 0 }
            ],
            "materials": [
                {
                    "pbrMetallicRoughness": {
                        "baseColorTexture": {
                            "index": 0,
                            "texCoord": 1
                        },
                        "metallicRoughnessTexture": {
                            "index": 1
                        }
                    },
                    "normalTexture": {
                        "index": 2,
                        "texCoord": 2,
                        "scale": 0.6
                    },
                    "occlusionTexture": {
                        "index": 3,
                        "strength": 0.4
                    },
                    "emissiveTexture": {
                        "index": 4,
                        "texCoord": 3
                    }
                }
            ]
        }
        """;

        var model = LoadModel(json);

        var result = GltfMaterialConverter.Convert(model);

        var material = Assert.Single(result);

        Assert.Equal(0, material.BaseColorTexture!.TextureIndex);
        Assert.Equal(1, material.BaseColorTexture.TexCoord);

        Assert.Equal(1, material.MetallicRoughnessTexture!.TextureIndex);
        Assert.Equal(0, material.MetallicRoughnessTexture.TexCoord);

        Assert.Equal(2, material.NormalTexture!.TextureIndex);
        Assert.Equal(2, material.NormalTexture.TexCoord);
        Assert.Equal(0.6f, material.NormalTexture.Scale);

        Assert.Equal(3, material.OcclusionTexture!.TextureIndex);
        Assert.Equal(0, material.OcclusionTexture.TexCoord);
        Assert.Equal(0.4f, material.OcclusionTexture.Strength);

        Assert.Equal(4, material.EmissiveTexture!.TextureIndex);
        Assert.Equal(3, material.EmissiveTexture.TexCoord);
    }

    private static ModelRoot LoadModel(string json)
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString());

        Directory.CreateDirectory(root);

        try
        {
            var filePath = Path.Combine(root, "model.gltf");

            File.WriteAllText(filePath, json);

            return ModelRoot.Load(filePath);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}