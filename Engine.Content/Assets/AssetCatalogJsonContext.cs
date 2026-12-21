using System.Text.Json.Serialization;

namespace Engine.Content.Assets;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AssetCatalogManifest))]
internal partial class AssetCatalogJsonContext : JsonSerializerContext
{
}
