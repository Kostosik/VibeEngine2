using BuildTools.Core.Runtime;
using Engine.Content.Assets;
using Engine.Core.Assets;

namespace Engine.Tests.Content;

public sealed class BrowserAssetPublisherTests
{
    [Fact]
    public async Task Publish_IndexesActualFilesAndReplacesStaleAssets()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var assets = Path.Combine(root, "source");
        var site = Path.Combine(root, "wwwroot");

        try
        {
            Directory.CreateDirectory(Path.Combine(assets, "Data"));
            Directory.CreateDirectory(site);
            File.WriteAllText(Path.Combine(site, "index.html"), "keep");
            File.WriteAllBytes(Path.Combine(assets, "Data", "first.bin"), [1, 2]);

            await BrowserAssetPublisher.PublishAsync(assets, site);

            var catalog = ReadCatalog(site);
            Assert.True(catalog.TryGet(new AssetPath("Data/first.bin"), out var entry));
            Assert.Equal(2, entry!.SizeBytes);
            Assert.Equal(new byte[] { 1, 2 },
                File.ReadAllBytes(Path.Combine(site, "Assets", "Data", "first.bin")));

            File.Delete(Path.Combine(assets, "Data", "first.bin"));
            File.WriteAllBytes(Path.Combine(assets, "Data", "second.bin"), [3]);
            await BrowserAssetPublisher.PublishAsync(assets, site);

            catalog = ReadCatalog(site);
            Assert.Single(catalog.GetAssets());
            Assert.True(catalog.Contains(new AssetPath("Data/second.bin")));
            Assert.False(File.Exists(Path.Combine(site, "Assets", "Data", "first.bin")));
            Assert.Equal("keep", File.ReadAllText(Path.Combine(site, "index.html")));

            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => BrowserAssetPublisher.PublishAsync(assets, site, cancelled.Token));
            Assert.True(ReadCatalog(site).Contains(new AssetPath("Data/second.bin")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static ManifestContentCatalog ReadCatalog(string site) =>
        new(AssetCatalogManifest.Deserialize(
            File.ReadAllBytes(Path.Combine(site, AssetCatalogManifest.FileName))));
}
