using Engine.Core.Math;
using Engine.Graphics3D.Models;

namespace Engine.Tests.Graphics;

public sealed class ModelMaterialDataTests
{
    [Fact]
    public void Default_HasExpectedValues()
    {
        var material = ModelMaterialData.Default;

        Assert.Null(material.Name);
        Assert.Equal(Vector4.One, material.BaseColorFactor);
        Assert.Equal(1f, material.MetallicFactor);
        Assert.Equal(1f, material.RoughnessFactor);
        Assert.Equal(Vector3.Zero, material.EmissiveFactor);
        Assert.Equal(ModelAlphaMode.Opaque, material.AlphaMode);
        Assert.Equal(0.5f, material.AlphaCutoff);
        Assert.False(material.DoubleSided);
    }

    [Fact]
    public void Constructor_StoresProvidedValues()
    {
        var material = new ModelMaterialData(
            name: "TestMaterial",
            baseColorFactor: new Vector4(0.8f, 0.6f, 0.4f, 0.9f),
            metallicFactor: 0.7f,
            roughnessFactor: 0.3f,
            emissiveFactor: new Vector3(0.2f, 0.1f, 0.05f),
            alphaMode: ModelAlphaMode.Blend,
            alphaCutoff: 0.25f,
            doubleSided: true);

        Assert.Equal("TestMaterial", material.Name);
        Assert.Equal(
            new Vector4(0.8f, 0.6f, 0.4f, 0.9f),
            material.BaseColorFactor);
        Assert.Equal(0.7f, material.MetallicFactor);
        Assert.Equal(0.3f, material.RoughnessFactor);
        Assert.Equal(
            new Vector3(0.2f, 0.1f, 0.05f),
            material.EmissiveFactor);
        Assert.Equal(ModelAlphaMode.Blend, material.AlphaMode);
        Assert.Equal(0.25f, material.AlphaCutoff);
        Assert.True(material.DoubleSided);
    }

    [Fact]
    public void Constructor_AcceptsAllAlphaModes()
    {
        foreach (var mode in Enum.GetValues<ModelAlphaMode>())
        {
            var material = new ModelMaterialData(
                alphaMode: mode);

            Assert.Equal(mode, material.AlphaMode);
        }
    }

    [Theory]
    [InlineData(-0.1f)]
    [InlineData(1.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Constructor_RejectsInvalidBaseColorFactor(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelMaterialData(
                baseColorFactor: new Vector4(value, 0f, 0f, 1f)));
    }

    [Theory]
    [InlineData(-0.1f)]
    [InlineData(1.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Constructor_RejectsInvalidEmissiveFactor(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelMaterialData(
                emissiveFactor: new Vector3(value, 0f, 0f)));
    }

    [Theory]
    [InlineData(-0.1f)]
    [InlineData(1.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Constructor_RejectsInvalidMetallicFactor(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelMaterialData(
                metallicFactor: value));
    }

    [Theory]
    [InlineData(-0.1f)]
    [InlineData(1.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Constructor_RejectsInvalidRoughnessFactor(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelMaterialData(
                roughnessFactor: value));
    }

    [Theory]
    [InlineData(-0.1f)]
    [InlineData(1.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Constructor_RejectsInvalidAlphaCutoff(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelMaterialData(
                alphaCutoff: value));
    }

    [Fact]
    public void Constructor_RejectsInvalidAlphaMode()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ModelMaterialData(
                alphaMode: (ModelAlphaMode)999));
    }
}