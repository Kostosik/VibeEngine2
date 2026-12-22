using Engine.Core.Assets;

namespace Engine.Tests.Assets;

public sealed class FileAssetSourceTests
{
    [Fact]
    public async Task LoadAndLoadAsync_RejectSymbolicLinkAssetRoot()
    {
        var tempRoot = Path.Combine(
            Path.GetTempPath(),
            $"VibeEngineAssetRootSymlink-{Guid.NewGuid():N}");

        var targetRoot = Path.Combine(tempRoot, "ExternalAssets");
        var assetRoot = Path.Combine(tempRoot, "Assets");

        Directory.CreateDirectory(targetRoot);

        File.WriteAllBytes(
            Path.Combine(targetRoot, "test.bin"),
            [1, 2, 3]);

        try
        {
            try
            {
                Directory.CreateSymbolicLink(
                    assetRoot,
                    targetRoot);
            }
            catch (Exception exception) when (
                exception is UnauthorizedAccessException or
                IOException or
                PlatformNotSupportedException)
            {
                // Symbolic links may be unavailable on this machine.
                return;
            }

            var source = new FileAssetSource(assetRoot);
            var path = new AssetPath("test.bin");

            Assert.Throws<InvalidOperationException>(
                () => source.Load(path));

            await Assert.ThrowsAsync<InvalidOperationException>(
                async () => await source.LoadAsync(path));
        }
        finally
        {
            if (Directory.Exists(assetRoot))
            {
                Directory.Delete(assetRoot);
            }

            if (Directory.Exists(targetRoot))
            {
                Directory.Delete(targetRoot, recursive: true);
            }

            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot);
            }
        }
    }

    [Fact]
    public async Task LoadAndLoadAsync_RejectSymbolicLinkOutsideAssetRoot()
    {
        var parent = Directory.CreateTempSubdirectory();

        var root = Path.Combine(parent.FullName, "Assets");
        var outside = Path.Combine(parent.FullName, "Outside");

        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);

        File.WriteAllText(
            Path.Combine(outside, "secret.txt"),
            "outside");

        var link = Path.Combine(root, "Linked");

        try
        {
            Directory.CreateSymbolicLink(link, outside);
        }
        catch (Exception exception) when (
            exception is UnauthorizedAccessException
                or PlatformNotSupportedException
                or IOException)
        {
            // Система не разрешает создавать символические ссылки.
            return;
        }

        var source = new FileAssetSource(root);
        var assetPath = new AssetPath("Linked/secret.txt");

        Assert.Throws<InvalidOperationException>(
            () => source.Load(assetPath));

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await source.LoadAsync(assetPath));
    }

    [Fact]
    public async Task LoadAndLoadAsyncRejectMissingNestedFile()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var source = new FileAssetSource(root.FullName);

            var path = new AssetPath(
                "MissingDirectory/test.bin");

            Assert.Throws<FileNotFoundException>(
                () => source.Load(path));

            await Assert.ThrowsAsync<FileNotFoundException>(
                async () => await source.LoadAsync(path));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsyncHonorsPreCanceledToken()
    {
        var source = new FileAssetSource(
            Path.GetTempPath());

        using var cancellation = new CancellationTokenSource();

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await source.LoadAsync(
                new AssetPath($"{Guid.NewGuid():N}.bin"),
                cancellation.Token));
    }

    [Fact]
    public async Task LoadAndLoadAsyncReturnSameContent()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var expected = new byte[] { 1, 2, 3 };

            File.WriteAllBytes(
                Path.Combine(root.FullName, "test.bin"),
                expected);

            var source = new FileAssetSource(root.FullName);
            var path = new AssetPath("test.bin");

            var sync = source.Load(path);
            var asyncData = await source.LoadAsync(path);

            Assert.Equal(expected, sync.ToArray());
            Assert.Equal(expected, asyncData.ToArray());
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task LoadAndLoadAsyncRejectDefaultPath()
    {
        var source = new FileAssetSource(
            Path.GetTempPath());

        Assert.Throws<ArgumentException>(
            () => source.Load(default));

        await Assert.ThrowsAsync<ArgumentException>(
            async () => await source.LoadAsync(default));
    }

    [Fact]
    public void LoadReturnsFileContent()
    {
        var root =
            Path.Combine(
                Path.GetTempPath(),
                Guid.NewGuid().ToString());

        Directory.CreateDirectory(root);

        try
        {
            var filePath =
                Path.Combine(
                    root,
                    "test.txt");

            File.WriteAllBytes(
                filePath,
                new byte[]
                {
                    1,
                    2,
                    3
                });

            var source =
                new FileAssetSource(root);

            var data =
                source.Load(
                    new AssetPath("test.txt"));

            Assert.Equal(
                new byte[]
                {
                    1,
                    2,
                    3
                },
                data.ToArray());
        }
        finally
        {
            Directory.Delete(
                root,
                true);
        }
    }

    [Fact]
    public void LoadThrowsForMissingFile()
    {
        var root =
            Path.Combine(
                Path.GetTempPath(),
                Guid.NewGuid().ToString());

        Directory.CreateDirectory(root);

        try
        {
            var source =
                new FileAssetSource(root);

            Assert.Throws<FileNotFoundException>(
                () =>
                {
                    source.Load(
                        new AssetPath(
                            "missing.txt"));
                });
        }
        finally
        {
            Directory.Delete(
                root,
                true);
        }
    }
}