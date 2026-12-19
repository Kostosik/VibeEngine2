using Engine.Core.Assets;

namespace Engine.Content.Assets;

/// <summary>Immutable catalog of a published asset package.</summary>
public sealed class ManifestContentCatalog : IContentCatalog
{
    private readonly Dictionary<AssetPath, ContentAsset> _assets;
    private readonly IReadOnlyList<ContentAsset> _snapshot;

    public ManifestContentCatalog(AssetCatalogManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        manifest.Validate();

        _assets = manifest.Assets.ToDictionary(
            entry => new AssetPath(entry.Path),
            entry => new ContentAsset(
                new AssetPath(entry.Path),
                Path.GetExtension(entry.Path),
                entry.SizeBytes,
                entry.LastModifiedUtc));

        _snapshot = Array.AsReadOnly(_assets.Values
            .OrderBy(asset => asset.Path.Value, StringComparer.Ordinal)
            .ToArray());
    }

    public IReadOnlyList<ContentAsset> GetAssets() => _snapshot;

    public bool Contains(AssetPath path) => _assets.ContainsKey(path);

    public bool TryGet(AssetPath path, out ContentAsset? asset) =>
        _assets.TryGetValue(path, out asset);

    // The package is immutable. Open a new catalog for a new publication.
    public void Refresh()
    {
    }
}
