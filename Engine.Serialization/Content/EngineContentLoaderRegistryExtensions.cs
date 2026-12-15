using Engine.Content.Loading;

namespace Engine.Serialization.Content;

public static class EngineContentLoaderRegistryExtensions
{
    public static void RegisterBuiltInLoaders(
        this IContentLoaderRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        registry.Register(
            new global::Engine.Serialization.Content.JsonParticleEffectContentLoader());

        registry.Register(
            new JsonScriptDefinitionContentLoader());

        registry.Register(
            new JsonTileSetContentLoader());

        registry.Register(
            new JsonTilemapContentLoader());
    }
}