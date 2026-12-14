using Engine.Content.Assets;
using Engine.Core.Assets;

namespace Engine.Content.HotReload;

public sealed class ContentHotReloadService
{
    private readonly IContentCatalog _catalog;
    private readonly IContentManager _content;

    private readonly Dictionary<
        AssetPath,
        ContentAsset> _knownAssets =
        new();

    public ContentHotReloadService(
        IContentCatalog catalog,
        IContentManager content)
    {
        ArgumentNullException.ThrowIfNull(
            catalog);

        ArgumentNullException.ThrowIfNull(
            content);

        _catalog = catalog;
        _content = content;

        RefreshSnapshot();
    }

    public IReadOnlyList<AssetPath> Update()
    {
        return UpdateDetailed()
            .Where(change =>
                change.Kind != ContentHotReloadChangeKind.Removed)
            .Select(change => change.Path)
            .ToArray();
    }

    public IReadOnlyList<ContentHotReloadChange> UpdateDetailed()
    {
        _catalog.Refresh();

        var currentAssets = _catalog.GetAssets();

        var currentPaths = new HashSet<AssetPath>(
            currentAssets.Select(asset => asset.Path));

        var changes = new List<(
            AssetPath Path,
            ContentHotReloadChangeKind Kind)>();

        foreach (var asset in currentAssets)
        {
            if (!_knownAssets.TryGetValue(
                    asset.Path,
                    out var previous))
            {
                changes.Add((
                    asset.Path,
                    ContentHotReloadChangeKind.Added));

                _knownAssets[asset.Path] = asset;
                continue;
            }

            if (HasChanged(previous, asset))
            {
                changes.Add((
                    asset.Path,
                    ContentHotReloadChangeKind.Modified));
            }

            _knownAssets[asset.Path] = asset;
        }

        var removedPaths = _knownAssets.Keys
            .Where(path => !currentPaths.Contains(path))
            .ToArray();

        foreach (var path in removedPaths)
        {
            _knownAssets.Remove(path);

            changes.Add((
                path,
                ContentHotReloadChangeKind.Removed));
        }

        return changes
            .Select(change => new ContentHotReloadChange(
                change.Path,
                change.Kind,
                _content.GetSourceDependents(change.Path)))
            .ToArray();
    }

    public bool Reload<T>(
        AssetPath path)
        where T : class
    {
        if (!_catalog.Contains(path))
        {
            return false;
        }

        if (!_content.IsLoaded<T>(path))
        {
            return false;
        }

        _content.Reload<T>(
            path);

        return true;
    }

    public void RefreshSnapshot()
    {
        _catalog.Refresh();

        _knownAssets.Clear();

        foreach (var asset in
                 _catalog.GetAssets())
        {
            _knownAssets.Add(
                asset.Path,
                asset);
        }
    }

    private static bool HasChanged(
        ContentAsset previous,
        ContentAsset current)
    {
        return previous.SizeBytes !=
                   current.SizeBytes ||
               previous.LastModifiedUtc !=
                   current.LastModifiedUtc ||
               !string.Equals(
                   previous.Extension,
                   current.Extension,
                   StringComparison.OrdinalIgnoreCase);
    }
}