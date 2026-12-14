using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Assets;

namespace Engine.Graphics3D.Models.Import;

internal sealed class GltfModelImporter :
    IContentImporter<GltfModelSourceData>
{
    public bool CanImport(ContentAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        return asset.Extension.Equals(
                   ".gltf",
                   StringComparison.OrdinalIgnoreCase) ||
               asset.Extension.Equals(
                   ".glb",
                   StringComparison.OrdinalIgnoreCase);
    }

    public GltfModelSourceData Import(
        AssetPath path,
        ReadOnlyMemory<byte> data)
    {
        return new GltfModelSourceData(data);
    }
}