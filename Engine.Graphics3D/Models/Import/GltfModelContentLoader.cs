using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Assets;

namespace Engine.Graphics3D.Models.Import;

public sealed class GltfModelContentLoader :
    IContentLoader<ModelData>
{
    public Type AssetType => typeof(ModelData);

    public bool CanLoad(ContentAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        return
            string.Equals(
                asset.Extension,
                ".gltf",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                asset.Extension,
                ".glb",
                StringComparison.OrdinalIgnoreCase);
    }

    public ModelData Load(
        AssetPath path,
        IContentLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var source = GltfModelSourceReader.Read(
            path,
            context);

        return GltfModelConverter.Convert(source);
    }

    object IContentLoader.Load(
        AssetPath path,
        IContentLoadContext context)
    {
        return Load(path, context);
    }
}