using Engine.Graphics.Resources;
using Engine.Graphics3D.Rendering;

namespace Engine.Tests.Graphics3D;

public sealed class PbrShaderSourceTests
{
    [Fact]
    public void CreateDescription_ProvidesGlslVariant()
    {
        var description = PbrShaderSource.CreateDescription();

        var variant = description.GetVariant(ShaderLanguage.Glsl);

        Assert.Equal(PbrShaderSource.Vertex, variant.VertexSource);
        Assert.Equal(PbrShaderSource.Fragment, variant.FragmentSource);
    }

    [Fact]
    public void VertexShader_MatchesVertex3DAttributeLayout()
    {
        Assert.Contains(
            "layout(location = 0) in vec3 aPosition",
            PbrShaderSource.Vertex);

        Assert.Contains(
            "layout(location = 1) in vec3 aNormal",
            PbrShaderSource.Vertex);

        Assert.Contains(
            "layout(location = 2) in vec2 aTexCoord",
            PbrShaderSource.Vertex);
    }

    [Theory]
    [InlineData("uBaseColorFactor")]
    [InlineData("uBaseColorAlpha")]
    [InlineData("uMetallicFactor")]
    [InlineData("uRoughnessFactor")]
    [InlineData("uEmissiveFactor")]
    [InlineData("uAlphaMode")]
    [InlineData("uAlphaCutoff")]
    [InlineData("uDoubleSided")]
    [InlineData("uNormalScale")]
    [InlineData("uOcclusionStrength")]
    public void FragmentShader_ContainsMaterialUniform(string uniform)
    {
        Assert.Contains(uniform, PbrShaderSource.Fragment);
    }

    [Theory]
    [InlineData("uBaseColorTexture")]
    [InlineData("uMetallicRoughnessTexture")]
    [InlineData("uNormalTexture")]
    [InlineData("uOcclusionTexture")]
    [InlineData("uEmissiveTexture")]
    public void FragmentShader_ContainsTextureSlots(string uniform)
    {
        Assert.Contains(uniform, PbrShaderSource.Fragment);
    }

    [Fact]
    public void FragmentShader_UsesExistingLightingContract()
    {
        Assert.Contains(
            "uDirectionalLightDirection",
            PbrShaderSource.Fragment);

        Assert.Contains(
            "uDirectionalLightColor",
            PbrShaderSource.Fragment);

        Assert.Contains(
            "uDirectionalLightIntensity",
            PbrShaderSource.Fragment);

        Assert.Contains(
            "uPointLights[MAX_POINT_LIGHTS]",
            PbrShaderSource.Fragment);

        Assert.Contains(
            "MAX_POINT_LIGHTS = 4",
            PbrShaderSource.Fragment);
    }

    [Fact]
    public void FragmentShader_UsesGltfMetallicRoughnessChannels()
    {
        Assert.Contains(
            "roughness *= materialSample.g",
            PbrShaderSource.Fragment);

        Assert.Contains(
            "metallic *= materialSample.b",
            PbrShaderSource.Fragment);
    }

    [Fact]
    public void FragmentShader_ContainsAlphaMaskAndNormalMapping()
    {
        Assert.Contains(
            "baseColor.a < uAlphaCutoff",
            PbrShaderSource.Fragment);

        Assert.Contains(
            "CalculateMappedNormal",
            PbrShaderSource.Fragment);
    }
}