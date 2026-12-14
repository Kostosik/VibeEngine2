using Engine.Content;
using Engine.Core.Assets;

namespace Engine.Content.HotReload;

public enum ContentHotReloadChangeKind
{
    Added,
    Modified,
    Removed
}

public sealed record ContentHotReloadChange(
    AssetPath Path,
    ContentHotReloadChangeKind Kind,
    IReadOnlyList<ContentAssetReference> Dependents);