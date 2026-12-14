using System.Text;
using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Assets;
using Engine.Graphics3D.Models.Import;

namespace Engine.Tests.Graphics3D;

public sealed class GltfModelContentLoaderTests
{
    private const string ModelJson =
        """
        {
            "asset": {
                "version": "2.0"
            }
        }
        """;

    [Theory]
    [InlineData(".gltf")]
    [InlineData(".GLTF")]
    [InlineData(".glb")]
    [InlineData(".GLB")]
    public void CanLoad_AcceptsGltfFormats(string extension)
    {
        var loader = new GltfModelContentLoader();
        var asset = CreateAsset(extension);

        Assert.True(loader.CanLoad(asset));
    }

    [Fact]
    public void CanLoad_RejectsUnsupportedFormat()
    {
        var loader = new GltfModelContentLoader();

        Assert.False(loader.CanLoad(CreateAsset(".obj")));
    }

    [Fact]
    public void Load_ReadsSourceAndReturnsModelData()
    {
        var loader = new GltfModelContentLoader();
        var path = new AssetPath("model.gltf");

        var context = new TestContentLoadContext(
            Encoding.UTF8.GetBytes(ModelJson));

        var result = loader.Load(path, context);

        Assert.Equal(0, result.SceneCount);
        Assert.Equal(0, result.NodeCount);
        Assert.Equal(0, result.MeshCount);
        Assert.Equal(0, result.MaterialCount);

        Assert.Equal(path, context.ReadPath);
    }

    private static ContentAsset CreateAsset(string extension)
    {
        return new ContentAsset(
            new AssetPath($"model{extension}"),
            extension,
            0,
            DateTime.UnixEpoch);
    }

    private sealed class TestContentLoadContext :
        IContentLoadContext
    {
        private readonly ReadOnlyMemory<byte> _source;

        public AssetPath? ReadPath { get; private set; }

        public TestContentLoadContext(byte[] source)
        {
            _source = source;
        }

        public ReadOnlyMemory<byte> ReadBytes(AssetPath path)
        {
            ReadPath = path;
            return _source;
        }

        public ReadOnlyMemory<byte> ReadDependencyBytes(
            AssetPath path)
        {
            throw new InvalidOperationException(
                "Unexpected external dependency.");
        }

        public T Load<T>(AssetPath path)
            where T : class
        {
            throw new NotSupportedException();
        }

        public ValueTask<ReadOnlyMemory<byte>> ReadBytesAsync(
            AssetPath path,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(ReadBytes(path));
        }

        public ValueTask<ReadOnlyMemory<byte>> ReadDependencyBytesAsync(
            AssetPath path,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(ReadDependencyBytes(path));
        }

        public ValueTask<T> LoadAsync<T>(
            AssetPath path,
            CancellationToken cancellationToken = default)
            where T : class
        {
            return ValueTask.FromException<T>(
                new NotSupportedException());
        }
    }
}