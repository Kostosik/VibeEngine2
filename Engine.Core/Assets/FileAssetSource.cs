namespace Engine.Core.Assets;

public sealed class FileAssetSource :
    IAssetSource,
    IAsyncAssetSource
{
    private readonly string _rootDirectory;

    public FileAssetSource(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            rootDirectory);

        _rootDirectory = Path.GetFullPath(
            rootDirectory);
    }

    public ReadOnlyMemory<byte> Load(AssetPath path)
    {
        var fullPath = ResolveAssetPath(path);

        return File.ReadAllBytes(fullPath);
    }

    public async ValueTask<ReadOnlyMemory<byte>> LoadAsync(
        AssetPath path,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var fullPath = ResolveAssetPath(
            path,
            cancellationToken);

        return await File.ReadAllBytesAsync(
                fullPath,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private string ResolveAssetPath(
        AssetPath path,
        CancellationToken cancellationToken = default)
    {
        if (!path.IsValid)
        {
            throw new ArgumentException(
                "Asset path is invalid.",
                nameof(path));
        }

        var fullPath = Path.GetFullPath(
            Path.Combine(
                _rootDirectory,
                path.Value));

        var relativePath = Path.GetRelativePath(
            _rootDirectory,
            fullPath);

        if (Path.IsPathRooted(relativePath) ||
            relativePath == "." ||
            relativePath == ".." ||
            relativePath.StartsWith(
                ".." + Path.DirectorySeparatorChar,
                StringComparison.Ordinal) ||
            relativePath.StartsWith(
                ".." + Path.AltDirectorySeparatorChar,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Asset path '{path}' escapes the asset root.");
        }

        try
        {
            EnsureNotReparsePoint(
                _rootDirectory,
                path);

            var currentPath = _rootDirectory;

            var segments = relativePath.Split(
                new[]
                {
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar
                },
                StringSplitOptions.RemoveEmptyEntries);

            FileAttributes attributes = default;

            foreach (var segment in segments)
            {
                cancellationToken
                    .ThrowIfCancellationRequested();

                currentPath = Path.Combine(
                    currentPath,
                    segment);

                attributes = EnsureNotReparsePoint(
                    currentPath,
                    path);
            }

            if ((attributes & FileAttributes.Directory) != 0)
            {
                throw new FileNotFoundException(
                    $"Asset '{path}' is not a file.",
                    fullPath);
            }
        }
        catch (DirectoryNotFoundException exception)
        {
            throw new FileNotFoundException(
                $"Asset '{path}' was not found.",
                fullPath,
                exception);
        }
        catch (FileNotFoundException exception)
            when (exception.FileName != fullPath)
        {
            throw new FileNotFoundException(
                $"Asset '{path}' was not found.",
                fullPath,
                exception);
        }

        return fullPath;
    }

    private static FileAttributes EnsureNotReparsePoint(
        string fullPath,
        AssetPath assetPath)
    {
        var attributes = File.GetAttributes(fullPath);

        if ((attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidOperationException(
                $"Asset path '{assetPath}' traverses " +
                "a symbolic link or reparse point.");
        }

        return attributes;
    }
}