using Engine.Content;
using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Assets;
using Engine.Graphics3D.Models.Import;
using SharpGLTF.Schema2;

namespace Engine.Tests.Graphics3D;

public sealed class GltfModelSourceReaderTests
{
    [Fact]
    public void Read_RegistersExternalBufferAsSourceDependency()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString());

        Directory.CreateDirectory(root);

        try
        {
            var modelsDirectory = Path.Combine(root, "Models");
            var buffersDirectory = Path.Combine(root, "Buffers");

            Directory.CreateDirectory(modelsDirectory);
            Directory.CreateDirectory(buffersDirectory);

            File.WriteAllText(
                Path.Combine(modelsDirectory, "model.gltf"),
                """
                {
                    "asset": {
                        "version": "2.0"
                    },
                    "buffers": [
                        {
                            "uri": "../Buffers/mesh.bin",
                            "byteLength": 4
                        }
                    ]
                }
                """);

            File.WriteAllBytes(
                Path.Combine(buffersDirectory, "mesh.bin"),
                [1, 2, 3, 4]);

            var modelPath = new AssetPath("Models/model.gltf");
            var bufferPath = new AssetPath("Buffers/mesh.bin");

            var catalog = new FileContentCatalog(root);

            using var content = new ContentManager(
                new FileAssetSource(root),
                catalog,
                new ContentLoaderRegistry());

            content.Register(new GltfTestLoader());

            // Загружаем модель через обычный Content Pipeline.
            var model = content.Load<ModelRoot>(modelPath);

            Assert.NotNull(model);

            // Проверяем, что внешний файл зарегистрирован
            // как зависимость основной модели.
            var dependent = new ContentAssetReference(
                typeof(ModelRoot),
                modelPath);

            Assert.Contains(
                dependent,
                content.GetSourceDependents(bufferPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Read_RejectsDependencyOutsideContentRoot()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString());

        Directory.CreateDirectory(root);

        try
        {
            var modelsDirectory = Path.Combine(root, "Models");
            Directory.CreateDirectory(modelsDirectory);

            File.WriteAllText(
                Path.Combine(modelsDirectory, "model.gltf"),
                """
                {
                    "asset": {
                        "version": "2.0"
                    },
                    "buffers": [
                        {
                            "uri": "../../outside.bin",
                            "byteLength": 4
                        }
                    ]
                }
                """);

            var modelPath = new AssetPath("Models/model.gltf");

            using var content = new ContentManager(
                new FileAssetSource(root),
                new FileContentCatalog(root),
                new ContentLoaderRegistry());

            content.Register(new GltfTestLoader());

            Assert.Throws<InvalidDataException>(
                () => content.Load<ModelRoot>(modelPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class GltfTestLoader : IContentLoader<ModelRoot>
    {
        public Type AssetType => typeof(ModelRoot);

        public ModelRoot Load(
            AssetPath path,
            IContentLoadContext context)
        {
            return GltfModelSourceReader.Read(path, context);
        }

        object IContentLoader.Load(
            AssetPath path,
            IContentLoadContext context)
        {
            return Load(path, context);
        }

        public bool CanLoad(ContentAsset asset)
        {
            return asset.Extension.Equals(
                ".gltf",
                StringComparison.OrdinalIgnoreCase);
        }
    }
}