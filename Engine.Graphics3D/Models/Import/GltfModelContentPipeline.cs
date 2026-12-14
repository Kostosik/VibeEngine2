using Engine.Content.Loading;

namespace Engine.Graphics3D.Models.Import;

public static class GltfModelContentPipeline
{
    public static IContentLoader<ModelData> CreateLoader()
    {
        return new ContentPipeline<
            GltfModelSourceData,
            ModelData>(
                new GltfModelImporter(),
                new GltfModelProcessor());
    }
}