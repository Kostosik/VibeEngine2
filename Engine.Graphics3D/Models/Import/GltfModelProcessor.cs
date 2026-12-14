using Engine.Content.Loading;
using Engine.Core.Assets;

namespace Engine.Graphics3D.Models.Import;

internal sealed class GltfModelProcessor :
    IContentProcessor<GltfModelSourceData, ModelData>
{
    public ModelData Process(
        AssetPath path,
        GltfModelSourceData source,
        IContentLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);

        var modelRoot = GltfModelSourceReader.Read(
            path,
            source.Data,
            context);

        return GltfModelConverter.Convert(modelRoot);
    }
}