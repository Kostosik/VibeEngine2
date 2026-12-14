using Engine.Core.Assets;

namespace Engine.Content;

public readonly record struct ContentAssetReference(
    Type AssetType,
    AssetPath Path);