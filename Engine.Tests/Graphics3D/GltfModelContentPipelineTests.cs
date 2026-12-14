using Engine.Content;
using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Assets;
using Engine.Graphics3D.Models;
using Engine.Graphics3D.Models.Import;

namespace Engine.Tests.Graphics3D;

public sealed class GltfModelContentPipelineTests
{
    private const string PngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p6sAAAAASUVORK5CYII=";

    [Theory]
    [InlineData(".gltf")]
    [InlineData(".GLTF")]
    [InlineData(".glb")]
    [InlineData(".GLB")]
    public void CreateLoader_RecognizesGltfAndGlb(string extension)
    {
        var loader = GltfModelContentPipeline.CreateLoader();

        var asset = new ContentAsset(
            new AssetPath($"model{extension}"),
            extension,
            0,
            DateTime.UnixEpoch);

        Assert.Equal(typeof(ModelData), loader.AssetType);
        Assert.True(loader.CanLoad(asset));
    }

    [Fact]
    public void CreateLoader_RejectsUnsupportedFormats()
    {
        var loader = GltfModelContentPipeline.CreateLoader();

        var asset = new ContentAsset(
            new AssetPath("model.obj"),
            ".obj",
            0,
            DateTime.UnixEpoch);

        Assert.False(loader.CanLoad(asset));
    }

    [Fact]
    public void Load_TracksExternalImageDependency()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            $"GltfPipeline-{Guid.NewGuid():N}");

        var modelDirectory = Path.Combine(root, "Models");
        var textureDirectory = Path.Combine(
            modelDirectory,
            "Textures");

        Directory.CreateDirectory(textureDirectory);

        try
        {
            var modelPath = new AssetPath(
                "Models/model.gltf");

            var imagePath = new AssetPath(
                "Models/Textures/albedo.png");

            File.WriteAllText(
                Path.Combine(modelDirectory, "model.gltf"),
                """
                {
                    "asset": {
                        "version": "2.0"
                    },
                    "images": [
                        {
                            "name": "Albedo",
                            "uri": "Textures/albedo.png"
                        }
                    ]
                }
                """);

            var expectedImageBytes =
                Convert.FromBase64String(PngBase64);

            File.WriteAllBytes(
                Path.Combine(textureDirectory, "albedo.png"),
                expectedImageBytes);

            var catalog = new FileContentCatalog(root);

            using var content = new ContentManager(
                new FileAssetSource(root),
                catalog,
                new ContentLoaderRegistry());

            content.Register<ModelData>(
                GltfModelContentPipeline.CreateLoader());

            var model = content.Load<ModelData>(modelPath);

            var image = Assert.Single(model.Images.ToArray());

            Assert.Equal("Albedo", image.Name);
            Assert.Equal("image/png", image.MimeType);
            Assert.Equal(
                expectedImageBytes,
                image.EncodedData.ToArray());

            var expectedDependent = new ContentAssetReference(
                typeof(ModelData),
                modelPath);

            Assert.Contains(
                expectedDependent,
                content.GetSourceDependents(imagePath));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void Load_GlbTracksExternalImageDependency()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            $"GltfGlb-{Guid.NewGuid():N}");

        var modelDirectory = Path.Combine(root, "Models");
        var textureDirectory = Path.Combine(modelDirectory, "Textures");

        Directory.CreateDirectory(textureDirectory);

        try
        {
            var modelPath = new AssetPath("Models/model.glb");
            var imagePath = new AssetPath("Models/Textures/albedo.png");

            const string json =
                """
            {
                "asset": {
                    "version": "2.0"
                },
                "images": [
                    {
                        "name": "Albedo",
                        "uri": "Textures/albedo.png"
                    }
                ]
            }
            """;

            File.WriteAllBytes(
                Path.Combine(modelDirectory, "model.glb"),
                CreateGlb(json));

            var expectedImageBytes =
                Convert.FromBase64String(PngBase64);

            File.WriteAllBytes(
                Path.Combine(textureDirectory, "albedo.png"),
                expectedImageBytes);

            using var content = new ContentManager(
                new FileAssetSource(root),
                new FileContentCatalog(root),
                new ContentLoaderRegistry());

            content.Register<ModelData>(
                GltfModelContentPipeline.CreateLoader());

            var model = content.Load<ModelData>(modelPath);

            var image = Assert.Single(model.Images.ToArray());

            Assert.Equal("Albedo", image.Name);
            Assert.Equal("image/png", image.MimeType);
            Assert.Equal(
                expectedImageBytes,
                image.EncodedData.ToArray());

            Assert.Contains(
                new ContentAssetReference(typeof(ModelData), modelPath),
                content.GetSourceDependents(imagePath));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static byte[] CreateGlb(string json)
    {
        var jsonBytes = System.Text.Encoding.UTF8.GetBytes(json);
        var paddedJsonLength = (jsonBytes.Length + 3) & ~3;
        var totalLength = 12 + 8 + paddedJsonLength;

        var result = new byte[totalLength];

        // GLB header
        System.Buffers.Binary.BinaryPrimitives
            .WriteUInt32LittleEndian(result.AsSpan(0, 4), 0x46546C67);

        System.Buffers.Binary.BinaryPrimitives
            .WriteUInt32LittleEndian(result.AsSpan(4, 4), 2);

        System.Buffers.Binary.BinaryPrimitives
            .WriteUInt32LittleEndian(result.AsSpan(8, 4), (uint)totalLength);

        // JSON chunk
        System.Buffers.Binary.BinaryPrimitives
            .WriteUInt32LittleEndian(result.AsSpan(12, 4), (uint)paddedJsonLength);

        System.Buffers.Binary.BinaryPrimitives
            .WriteUInt32LittleEndian(result.AsSpan(16, 4), 0x4E4F534A);

        result.AsSpan(20, paddedJsonLength).Fill(0x20);
        jsonBytes.CopyTo(result.AsSpan(20));

        return result;
    }
}