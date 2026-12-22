using Engine.Audio.Data;
using Engine.Audio.Loading;
using Engine.Core.Assets;

namespace Engine.Tests.Audio;

public sealed class AssetAudioDataProviderTests
{
    [Fact]
    public async Task LoadAsync_UsesAsyncAssetSource()
    {
        var source = new TestAssetSource();
        var provider = CreateProvider(source);

        var result = await provider.LoadAsync(
            new AssetPath("test.custom"));

        Assert.Equal(1, source.AsyncLoadCount);
        Assert.Equal(0, source.SyncLoadCount);
        Assert.Equal(8000, result.SampleRate);
        Assert.Equal(3, result.FrameCount);
    }

    [Fact]
    public async Task LoadAsync_RejectsCancelledRequest()
    {
        var source = new TestAssetSource();
        var provider = CreateProvider(source);

        using var cancellation = new CancellationTokenSource();

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () =>
            {
                await provider.LoadAsync(
                    new AssetPath("test.custom"),
                    cancellation.Token);
            });

        Assert.Equal(0, source.AsyncLoadCount);
        Assert.Equal(0, source.SyncLoadCount);
    }

    [Fact]
    public async Task LoadAsync_RejectsSyncOnlyAssetSource()
    {
        var provider = CreateProvider(
            new SyncOnlyAssetSource());

        await Assert.ThrowsAsync<NotSupportedException>(
            async () =>
            {
                await provider.LoadAsync(
                    new AssetPath("test.custom"));
            });
    }

    [Fact]
    public void Load_PreservesSynchronousLoading()
    {
        var source = new TestAssetSource();
        var provider = CreateProvider(source);

        var result = provider.Load(
            new AssetPath("test.custom"));

        Assert.Equal(1, source.SyncLoadCount);
        Assert.Equal(0, source.AsyncLoadCount);
        Assert.Equal(3, result.FrameCount);
    }

    private static AssetAudioDataProvider CreateProvider(
        IAssetSource source)
    {
        var loader = new AudioLoader(
            new IAudioDecoder[]
            {
                new TestDecoder()
            });

        return new AssetAudioDataProvider(
            source,
            loader);
    }

    private sealed class TestAssetSource :
        IAssetSource,
        IAsyncAssetSource
    {
        public int SyncLoadCount { get; private set; }

        public int AsyncLoadCount { get; private set; }

        public ReadOnlyMemory<byte> Load(AssetPath path)
        {
            SyncLoadCount++;

            return new byte[] { 1, 2, 3 };
        }

        public ValueTask<ReadOnlyMemory<byte>> LoadAsync(
            AssetPath path,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            AsyncLoadCount++;

            return ValueTask.FromResult<ReadOnlyMemory<byte>>(
                new byte[] { 1, 2, 3 });
        }
    }

    private sealed class SyncOnlyAssetSource :
        IAssetSource
    {
        public ReadOnlyMemory<byte> Load(AssetPath path)
        {
            return new byte[] { 1, 2, 3 };
        }
    }

    private sealed class TestDecoder : IAudioDecoder
    {
        public bool CanDecode(AssetPath path)
        {
            return Path.GetExtension(path.Value) == ".custom";
        }

        public AudioData Decode(
            ReadOnlyMemory<byte> data,
            AssetPath path)
        {
            return new AudioData(
                8000,
                AudioFormat.Mono8,
                data);
        }
    }
}