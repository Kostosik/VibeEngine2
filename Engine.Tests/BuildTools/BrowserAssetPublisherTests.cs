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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Publish_RejectsOverlapThroughLinkedParent(bool aliasSite)
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var real = Path.Combine(root, "real");
        var site = Path.Combine(real, "wwwroot");
        var source = Path.Combine(site, "Assets", "input");
        var alias = Path.Combine(root, "alias");

        try
        {
            Directory.CreateDirectory(source);
            var original = Path.Combine(source, "original.bin");
            var sibling = Path.Combine(site, "Assets", "keep.bin");
            File.WriteAllBytes(original, [1]);
            File.WriteAllBytes(sibling, [2]);

            try
            {
                Directory.CreateSymbolicLink(alias, real);
            }
            catch (Exception exception) when (OperatingSystem.IsWindows() &&
                exception is IOException or UnauthorizedAccessException)
            {
                // Windows may require Developer Mode or elevated privileges to create symlinks.
                return;
            }

            var aliasRoot = Path.Combine(alias, "wwwroot");
            var sourcePath = aliasSite ? source : Path.Combine(aliasRoot, "Assets", "input");
            var sitePath = aliasSite ? aliasRoot : site;

            await Assert.ThrowsAsync<InvalidDataException>(
                () => BrowserAssetPublisher.PublishAsync(sourcePath, sitePath));

            Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(original));
            Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(sibling));
            Assert.False(File.Exists(Path.Combine(site, AssetCatalogManifest.FileName)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Publish_WhenBackupCleanupIsDenied_StillInstallsPackage()
    {
        // Unix directory permissions provide a deterministic cleanup failure
        // when running as an ordinary Linux user.
        if (!OperatingSystem.IsLinux())
            return;

        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var assets = Path.Combine(root, "source");
        var site = Path.Combine(root, "wwwroot");
        var oldAssets = Path.Combine(site, "Assets");
        var lockedDirectory = Path.Combine(oldAssets, "locked");
        const UnixFileMode writable =
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

        try
        {
            Directory.CreateDirectory(assets);
            Directory.CreateDirectory(lockedDirectory);
            File.WriteAllBytes(Path.Combine(assets, "new.bin"), [1]);
            File.WriteAllBytes(Path.Combine(lockedDirectory, "old.bin"), [2]);
            File.SetUnixFileMode(lockedDirectory, UnixFileMode.UserRead | UnixFileMode.UserExecute);

            await BrowserAssetPublisher.PublishAsync(assets, site);

            Assert.True(ReadCatalog(site).Contains(new AssetPath("new.bin")));
            Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(Path.Combine(oldAssets, "new.bin")));
            Assert.False(Directory.Exists(lockedDirectory));
        }
        finally
        {
            if (Directory.Exists(lockedDirectory))
                File.SetUnixFileMode(lockedDirectory, writable);

            if (Directory.Exists(site))
            {
                foreach (var staging in Directory.EnumerateDirectories(site, ".asset-publish-*"))
                {
                    var backup = Path.Combine(staging, "previous-assets", "locked");
                    if (Directory.Exists(backup))
                        File.SetUnixFileMode(backup, writable);
                }
            }

            Directory.Delete(root, recursive: true);
        }
    }

    private static ManifestContentCatalog ReadCatalog(string site) =>
        new(AssetCatalogManifest.Deserialize(
            File.ReadAllBytes(Path.Combine(site, AssetCatalogManifest.FileName))));
}
