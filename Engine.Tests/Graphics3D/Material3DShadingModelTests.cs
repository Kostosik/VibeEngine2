public sealed class Material3DShadingModelTests
{
    [Fact]
    public void LegacyConstructor_UsesLegacyShadingPath()
    {
        var material = new Material3D(
            new MaterialColor(0.2f, 0.4f, 0.6f));

        Assert.False(material.UsesPbr);
    }

    [Fact]
    public void PbrConstructor_UsesPbrShadingPath()
    {
        var pbr = new MaterialPbrData();

        var material = new Material3D(pbr);

        Assert.True(material.UsesPbr);
        Assert.Same(pbr, material.Pbr);
    }

    [Fact]
    public void DefaultMaterial_UsesLegacyShadingPath()
    {
        Assert.False(Material3D.Default.UsesPbr);
    }
}