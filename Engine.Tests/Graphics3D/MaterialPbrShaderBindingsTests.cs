using Engine.Core.Math;
using Engine.Graphics.Rendering;
using Engine.Graphics.Resources;

namespace Engine.Tests.Graphics3D;

public sealed class MaterialPbrShaderBindingsTests
{
    [Fact]
    public void Apply_WritesPbrParametersAndBindsAllTextures()
    {
        var handles = new[]
        {
            new TextureHandle(1),
            new TextureHandle(2),
            new TextureHandle(3),
            new TextureHandle(4),
            new TextureHandle(5)
        };

        var material = new MaterialPbrData(
            name: "Test",
            baseColorFactor: new MaterialColor(0.8f, 0.6f, 0.4f, 0.9f),
            metallicFactor: 0.7f,
            roughnessFactor: 0.3f,
            emissiveFactor: new Vector3(0.1f, 0.2f, 0.3f),
            alphaMode: MaterialAlphaMode.Mask,
            alphaCutoff: 0.4f,
            doubleSided: true,
            baseColorTexture: handles[0],
            metallicRoughnessTexture: handles[1],
            normalTexture: handles[2],
            occlusionTexture: handles[3],
            emissiveTexture: handles[4],
            normalScale: 0.75f,
            occlusionStrength: 0.6f);

        var parameters = new RecordingParameterWriter();
        var resources = new RecordingResourceBinder();

        MaterialPbrShaderBindings.Apply(
            material,
            parameters,
            resources);

        Assert.Equal(
            new Vector3(0.8f, 0.6f, 0.4f),
            parameters.Vectors["uBaseColorFactor"]);

        Assert.Equal(0.9f, parameters.Floats["uBaseColorAlpha"]);
        Assert.Equal(0.7f, parameters.Floats["uMetallicFactor"]);
        Assert.Equal(0.3f, parameters.Floats["uRoughnessFactor"]);

        Assert.Equal(
            new Vector3(0.1f, 0.2f, 0.3f),
            parameters.Vectors["uEmissiveFactor"]);

        Assert.Equal(
            (int)MaterialAlphaMode.Mask,
            parameters.Integers["uAlphaMode"]);

        Assert.Equal(0.4f, parameters.Floats["uAlphaCutoff"]);
        Assert.Equal(1, parameters.Integers["uDoubleSided"]);
        Assert.Equal(0.75f, parameters.Floats["uNormalScale"]);
        Assert.Equal(0.6f, parameters.Floats["uOcclusionStrength"]);

        Assert.Equal(handles[0], resources.Textures["uBaseColorTexture"]);
        Assert.Equal(handles[1], resources.Textures["uMetallicRoughnessTexture"]);
        Assert.Equal(handles[2], resources.Textures["uNormalTexture"]);
        Assert.Equal(handles[3], resources.Textures["uOcclusionTexture"]);
        Assert.Equal(handles[4], resources.Textures["uEmissiveTexture"]);

        Assert.All(
            new[]
            {
                "uHasBaseColorTexture",
                "uHasMetallicRoughnessTexture",
                "uHasNormalTexture",
                "uHasOcclusionTexture",
                "uHasEmissiveTexture"
            },
            name => Assert.Equal(1, parameters.Integers[name]));
    }

    [Fact]
    public void Apply_WithoutTextures_DisablesAllTextureSlots()
    {
        var material = new MaterialPbrData();

        var parameters = new RecordingParameterWriter();
        var resources = new RecordingResourceBinder();

        MaterialPbrShaderBindings.Apply(
            material,
            parameters,
            resources);

        Assert.Empty(resources.Textures);

        Assert.Equal(0, parameters.Integers["uHasBaseColorTexture"]);
        Assert.Equal(0, parameters.Integers["uHasMetallicRoughnessTexture"]);
        Assert.Equal(0, parameters.Integers["uHasNormalTexture"]);
        Assert.Equal(0, parameters.Integers["uHasOcclusionTexture"]);
        Assert.Equal(0, parameters.Integers["uHasEmissiveTexture"]);
    }

    [Fact]
    public void Apply_RejectsNullArguments()
    {
        var parameters = new RecordingParameterWriter();
        var resources = new RecordingResourceBinder();

        Assert.Throws<ArgumentNullException>(
            () => MaterialPbrShaderBindings.Apply(
                null!,
                parameters,
                resources));

        Assert.Throws<ArgumentNullException>(
            () => MaterialPbrShaderBindings.Apply(
                new MaterialPbrData(),
                null!,
                resources));

        Assert.Throws<ArgumentNullException>(
            () => MaterialPbrShaderBindings.Apply(
                new MaterialPbrData(),
                parameters,
                null!));
    }

    private sealed class RecordingParameterWriter : IShaderParameterWriter
    {
        public Dictionary<string, int> Integers { get; } = new();

        public Dictionary<string, float> Floats { get; } = new();

        public Dictionary<string, Vector2> Vectors2 { get; } = new();

        public Dictionary<string, Vector3> Vectors { get; } = new();

        public Dictionary<string, Matrix4x4> Matrices { get; } = new();

        public void SetInt32(string name, int value) =>
            Integers.Add(name, value);

        public void SetFloat(string name, float value) =>
            Floats.Add(name, value);

        public void SetVector2(string name, Vector2 value) =>
            Vectors2.Add(name, value);

        public void SetVector3(string name, Vector3 value) =>
            Vectors.Add(name, value);

        public void SetMatrix4x4(string name, Matrix4x4 value) =>
            Matrices.Add(name, value);
    }

    private sealed class RecordingResourceBinder : IShaderResourceBinder
    {
        public Dictionary<string, TextureHandle> Textures { get; } = new();

        public Dictionary<string, TextureSamplerDescription> Samplers { get; } = new();

        public void SetTexture(string name, TextureHandle texture) =>
            Textures.Add(name, texture);

        public void SetSampler(
            string name,
            TextureSamplerDescription sampler) =>
            Samplers.Add(name, sampler);
    }
}