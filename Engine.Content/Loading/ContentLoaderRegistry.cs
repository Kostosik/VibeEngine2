using Engine.Content.Assets;

namespace Engine.Content.Loading;

public sealed class ContentLoaderRegistry :
    IContentLoaderRegistry
{
    private readonly object _sync = new();

    private volatile IContentLoader[] _loaders =
        Array.Empty<IContentLoader>();

    public void Register<T>(
        IContentLoader<T> loader)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(loader);

        lock (_sync)
        {
            var current = _loaders;

            var updated =
                new IContentLoader[current.Length + 1];

            Array.Copy(
                current,
                updated,
                current.Length);

            updated[current.Length] = loader;

            _loaders = updated;
        }
    }

    public bool TryGet<T>(
        ContentAsset asset,
        out IContentLoader<T>? loader)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(asset);

        var snapshot = _loaders;

        IContentLoader<T>? match = null;

        foreach (var candidate in snapshot)
        {
            if (candidate.AssetType != typeof(T))
            {
                continue;
            }

            if (!candidate.CanLoad(asset))
            {
                continue;
            }

            if (match is not null)
            {
                throw new InvalidOperationException(
                    $"Multiple content loaders can load " +
                    $"'{asset.Path}' as '{typeof(T).Name}'.");
            }

            match = (IContentLoader<T>)candidate;
        }

        loader = match;

        return match is not null;
    }

    public IReadOnlyList<IContentLoader> FindLoaders(
        ContentAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        var snapshot = _loaders;

        return snapshot
            .Where(loader => loader.CanLoad(asset))
            .ToArray();
    }

    public void Clear()
    {
        lock (_sync)
        {
            _loaders = Array.Empty<IContentLoader>();
        }
    }
}