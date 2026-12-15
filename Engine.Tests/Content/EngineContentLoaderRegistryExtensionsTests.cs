using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Assets;
using Engine.Graphics.Tilemaps;
using Engine.Particles;
using Engine.Scripting;
using Engine.Serialization.Content;

namespace Engine.Tests.Content;

public sealed class EngineContentLoaderRegistryExtensionsTests
{
    [Theory]
    [InlineData(
        "effects/fire.particle.json",
        typeof(ParticleEffectDefinition))]
    [InlineData(
        "scripts/door.script.json",
        typeof(ScriptDefinition))]
    [InlineData(
        "world/main.tileset.json",
        typeof(TileSetDefinition))]
    [InlineData(
        "world/main.tilemap.json",
        typeof(TilemapDefinition))]
    public void RegisterBuiltInLoaders_RegistersExpectedLoader(
        string path,
        Type expectedAssetType)
    {
        var registry = new ContentLoaderRegistry();

        registry.RegisterBuiltInLoaders();

        var asset = new ContentAsset(
            new AssetPath(path),
            ".json",
            0,
            DateTime.UnixEpoch);

        var loader = Assert.Single(
            registry.FindLoaders(asset));

        Assert.Equal(
            expectedAssetType,
            loader.AssetType);
    }
}