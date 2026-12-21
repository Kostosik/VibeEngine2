using System.Diagnostics;
using Engine.Content.Assets;

namespace BuildTools.Core.Runtime;

/// <summary>Prepares the asset part of an already published web package.</summary>
public static class BrowserAssetPublisher
{
    /// <summary>
    /// Replaces the package's Assets directory and catalog. Call during publishing,
    /// not while the package is being served or another publish is running.
    /// </summary>
    public static async Task PublishAsync(
        string assetsDirectory,
        string wwwrootDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assetsDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(wwwrootDirectory);

        var source = Path.GetFullPath(assetsDirectory);
        var site = Path.GetFullPath(wwwrootDirectory);

        if (!Directory.Exists(source))
            throw new DirectoryNotFoundException(source);
        if (!Directory.Exists(site))
            throw new DirectoryNotFoundException(site);

        if (IsInside(source, site) || IsInside(site, source))
            throw new ArgumentException("Assets source and published site must not overlap.");

        // A link in an ancestor can hide a physical source/output overlap.
        RejectReparsePointsInDirectoryChain(source);
        RejectReparsePointsInDirectoryChain(site);

        var destination = Path.Combine(site, AssetCatalogManifest.AssetsDirectoryName);
        var manifest = Path.Combine(site, AssetCatalogManifest.FileName);

        if (File.Exists(destination) || Directory.Exists(manifest))
            throw new IOException("Invalid browser asset output paths.");
        if (Directory.Exists(destination))
            RejectReparsePoint(destination);
        if (File.Exists(manifest))
            RejectReparsePoint(manifest);

        var staging = Path.Combine(site, $".asset-publish-{Guid.NewGuid():N}");
        var stagedAssets = Path.Combine(staging, "new-assets");
        var stagedManifest = Path.Combine(staging, "new-catalog.json");
        var backupAssets = Path.Combine(staging, "previous-assets");
        var backupManifest = Path.Combine(staging, "previous-catalog.json");
        var preserveStaging = false;
        try
        {
            Directory.CreateDirectory(stagedAssets);
            var entries = new List<AssetCatalogEntry>();

            foreach (var file in EnumerateFiles(source, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(source, file)
                    .Replace(Path.DirectorySeparatorChar, '/');
                var path = AssetCatalogManifest.ValidatePath(relative);
                var output = Path.Combine(stagedAssets,
                    path.Value.Replace('/', Path.DirectorySeparatorChar));

                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                await using (var input = File.OpenRead(file))
                await using (var target = File.Open(output, FileMode.CreateNew))
                    await input.CopyToAsync(target, cancellationToken);

                entries.Add(new AssetCatalogEntry(
                    path.Value,
                    new FileInfo(output).Length,
                    File.GetLastWriteTimeUtc(file)));
            }

            var catalog = new AssetCatalogManifest
            {
                Assets = entries.OrderBy(entry => entry.Path, StringComparer.Ordinal).ToArray()
            };
            await File.WriteAllBytesAsync(
                stagedManifest, catalog.Serialize(), cancellationToken);

            // Install only a fully prepared package. No cancellation between moves.
            cancellationToken.ThrowIfCancellationRequested();
            var installedAssets = false;
            var installedManifest = false;
            try
            {
                if (Directory.Exists(destination))
                    Directory.Move(destination, backupAssets);
                if (File.Exists(manifest))
                    File.Move(manifest, backupManifest);

                Directory.Move(stagedAssets, destination);
                installedAssets = true;
                File.Move(stagedManifest, manifest);
                installedManifest = true;
            }
            catch (Exception installError)
            {
                try
                {
                    if (installedManifest)
                        File.Delete(manifest);
                    if (installedAssets)
                        Directory.Delete(destination, recursive: true);
                    if (Directory.Exists(backupAssets))
                        Directory.Move(backupAssets, destination);
                    if (File.Exists(backupManifest))
                        File.Move(backupManifest, manifest);
                }
                catch (Exception rollbackError)
                {
                    preserveStaging = true;
                    throw new AggregateException(
                        $"Asset publish failed. Backups were retained in '{staging}'.",
                        installError, rollbackError);
                }
                throw;
            }
        }
        finally
        {
            if (!preserveStaging)
                TryDeleteStagingDirectory(staging);
        }
    }

    private static void TryDeleteStagingDirectory(string staging)
    {
        try
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Cleanup must not mask the publish/rollback result.
            Trace.TraceWarning(
                "Browser asset staging cleanup failed for '{0}': {1}",
                staging, exception.Message);
        }
    }

    private static IEnumerable<string> EnumerateFiles(
        string directory,
        CancellationToken cancellationToken)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attributes = File.GetAttributes(entry);

            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"Asset package contains a symbolic link: '{entry}'.");

            if ((attributes & FileAttributes.Directory) != 0)
            {
                foreach (var file in EnumerateFiles(entry, cancellationToken))
                    yield return file;
            }
            else
            {
                yield return entry;
            }
        }
    }

    private static void RejectReparsePointsInDirectoryChain(string directory)
    {
        for (DirectoryInfo? current = new(directory); current is not null; current = current.Parent)
            RejectReparsePoint(current.FullName);
    }

    private static void RejectReparsePoint(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException($"Asset package path is a symbolic link: '{path}'.");
    }

    private static bool IsInside(string root, string candidate)
    {
        var relative = Path.GetRelativePath(root, candidate);
        return relative == "." ||
            (!Path.IsPathRooted(relative) &&
             relative != ".." &&
             !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));
    }
}
