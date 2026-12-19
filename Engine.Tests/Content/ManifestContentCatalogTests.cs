using Engine.Content.Assets;
using Engine.Core.Assets;

namespace Engine.Tests.Content;

public sealed class ManifestContentCatalogTests
{
    private static readonly DateTime Timestamp = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void PublishedManifest_RoundTripsIntoImmutableCatalog()
    {
        var manifest = new AssetCatalogManifest
        {
            Assets =
            [
                new("Textures/Grass.png", 42, Timestamp),
                new("Data/Level.json", 14, Timestamp)
            ]
        };

        var catalog = new ManifestContentCatalog(
            AssetCatalogManifest.Deserialize(manifest.Serialize()));
        manifest.Assets[0] = new("Other.bin", 1, Timestamp);

        catalog.Refresh();

        Assert.Equal(2, catalog.GetAssets().Count);
        Assert.True(catalog.TryGet(new AssetPath("Textures/Grass.png"), out var asset));
        Assert.Equal(".png", asset!.Extension);
        Assert.Equal(42, asset.SizeBytes);
        Assert.Equal(Timestamp, asset.LastModifiedUtc);
        Assert.False(catalog.Contains(new AssetPath("Other.bin")));
        Assert.False(catalog.Contains(new AssetPath("textures/grass.png")));
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("/absolute.txt")]
    [InlineData("folder/../outside.txt")]
    [InlineData("folder//file.txt")]
    [InlineData("https://example.com/file")]
    [InlineData("folder/%2e%2e/file")]
    [InlineData("folder\\file")]
    public void InvalidPackagePaths_AreRejected(string path)
    {
        var manifest = new AssetCatalogManifest
        {
            Assets = [new(path, 1, Timestamp)]
        };

        Assert.Throws<InvalidDataException>(() => manifest.Serialize());
    }

    [Theory]
    [InlineData("A.bin", "a.bin")]
    [InlineData("Data/first.bin", "data/second.bin")]
    [InlineData("Data", "Data/first.bin")]
    [InlineData("Data/first.bin", "Data")]
    public void ConflictingPackagePaths_AreRejected(string first, string second)
    {
        var manifest = new AssetCatalogManifest
        {
            Assets = [new(first, 1, Timestamp), new(second, 1, Timestamp)]
        };

        Assert.Throws<InvalidDataException>(() => new ManifestContentCatalog(manifest));
    }

    [Fact]
    public void MissingMetadataOrUnknownVersion_IsRejected()
    {
        Assert.Throws<InvalidDataException>(() =>
            AssetCatalogManifest.Deserialize("""{"version":2,"assets":[]}"""u8));
        Assert.Throws<InvalidDataException>(() =>
            AssetCatalogManifest.Deserialize("""{"version":1,"assets":[{"path":"a.bin"}]}"""u8));
        Assert.Throws<InvalidDataException>(() =>
            AssetCatalogManifest.Deserialize("""{"assets":[]}"""u8));
    }
}
