using Engine.Core.Assets;

namespace Engine.Tests.Assets;

public sealed class AssetPathTests
{
    [Theory]
    [InlineData("Textures//Grass.png", "Textures/Grass.png")]
    [InlineData("Textures/./Grass.png", "Textures/Grass.png")]
    [InlineData("./Textures/Grass.png", "Textures/Grass.png")]
    [InlineData("Textures\\Grass.png", "Textures/Grass.png")]
    [InlineData("Textures/Grass.png/", "Textures/Grass.png")]
    [InlineData("Data/a #ü.bin", "Data/a #ü.bin")]
    public void ConstructorNormalizesRelativePaths(
    string value,
    string expected)
    {
        var path = new AssetPath(value);

        Assert.True(path.IsValid);
        Assert.Equal(expected, path.Value);
    }

    [Theory]
    [InlineData("../Grass.png")]
    [InlineData("Textures/../Grass.png")]
    [InlineData("/Textures/Grass.png")]
    [InlineData("\\Textures\\Grass.png")]
    [InlineData("C:/Textures/Grass.png")]
    [InlineData("C:Grass.png")]
    [InlineData("https://example.com/file")]
    [InlineData("Textures/\0Grass.png")]
    [InlineData("Textures/ /Grass.png")]
    [InlineData(".")]
    [InlineData("././")]
    public void ConstructorRejectsInvalidPaths(string value)
    {
        Assert.Throws<ArgumentException>(
            () => new AssetPath(value));
    }

    [Fact]
    public void EquivalentPathsHaveSameIdentity()
    {
        var first = new AssetPath("Textures/Grass.png");
        var second = new AssetPath("Textures\\.\\Grass.png");

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void PathIdentityIsCaseSensitive()
    {
        Assert.NotEqual(
            new AssetPath("Textures/Grass.png"),
            new AssetPath("textures/grass.png"));
    }

    [Fact]
    public void DefaultPathIsInvalid()
    {
        var path = default(AssetPath);

        Assert.False(path.IsValid);
        Assert.Equal(string.Empty, path.ToString());
    }

    [Fact]
    public void PathNormalizesDirectorySeparators()
    {
        var path =
            new AssetPath(
                "Textures\\Tiles\\Grass.png");

        Assert.Equal(
            "Textures/Tiles/Grass.png",
            path.Value);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("\\")]
    [InlineData("///")]
    public void ConstructorRejectsPathsThatNormalizeToEmpty(
    string value)
    {
        Assert.Throws<ArgumentException>(
            () => new AssetPath(value));
    }
}