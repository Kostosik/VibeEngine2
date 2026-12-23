using Engine.Audio;
using Engine.Audio.Data;
using Engine.Audio.Loading;
using Engine.Audio.Null;
using Engine.Content;
using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Assets;
using Engine.Runtime.Audio.Content;
using Engine.Hosting.Desktop;
using System.Diagnostics;

namespace Engine.Tests.Audio;

public sealed class AudioContentIntegrationTests
    : IDisposable
{
    private static readonly AssetPath s_path =
        new("test.custom");

    private readonly string _root;

    private readonly ContentManager _content;

    private readonly ContentAudioDataProvider _provider;

    public AudioContentIntegrationTests()
    {
        _root = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(_root);

        File.WriteAllBytes(
            Path.Combine(_root, "test.custom"),
            new byte[] { 1, 2, 3, 4 });

        var loaders = new ContentLoaderRegistry();

        loaders.RegisterAudioLoaders(
            new AudioLoader(
                new[] { new TestDecoder() }));

        _content = new ContentManager(
            new FileAssetSource(_root),
            new FileContentCatalog(_root),
            loaders);

        _provider = new ContentAudioDataProvider(_content);
    }

    [Fact]
    public void Load_DecodesAndReleasesContentReference()
    {
        var data = _provider.Load(s_path);

        Assert.Equal(8000, data.SampleRate);
        Assert.Equal(AudioFormat.Mono8, data.Format);
        Assert.Equal(4, data.FrameCount);

        Assert.Equal(
            new byte[] { 1, 2, 3, 4 },
            data.Samples.ToArray());

        Assert.False(
            _content.IsLoaded<AudioData>(s_path));
    }

    [Fact]
    public async Task LoadAsync_DecodesAndReleasesContentReference()
    {
        var data = await _provider.LoadAsync(s_path);

        Assert.Equal(8000, data.SampleRate);
        Assert.Equal(AudioFormat.Mono8, data.Format);
        Assert.Equal(4, data.FrameCount);

        Assert.False(
            _content.IsLoaded<AudioData>(s_path));
    }

    [Fact]
    public void Load_PreservesExternalContentReference()
    {
        var retained = _content.Load<AudioData>(s_path);

        var data = _provider.Load(s_path);

        Assert.Same(retained, data);

        Assert.True(
            _content.IsLoaded<AudioData>(s_path));

        Assert.True(
            _content.Unload<AudioData>(s_path));

        Assert.False(
            _content.IsLoaded<AudioData>(s_path));
    }

    [Fact]
    public async Task LoadAsync_PreCancelledRequestPreservesReference()
    {
        var retained = _content.Load<AudioData>(s_path);

        using var cancellation =
            new CancellationTokenSource();

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () =>
            {
                await _provider.LoadAsync(
                    s_path,
                    cancellation.Token);
            });

        Assert.True(
            _content.IsLoaded<AudioData>(s_path));

        Assert.True(
            _content.Unload<AudioData>(s_path));

        Assert.False(
            _content.IsLoaded<AudioData>(s_path));
    }

    [Fact]
    public void AudioManager_CachesBufferWithoutRetainingContent()
    {
        using var audio = new AudioManager(
            _provider,
            new NullAudioDevice());

        var first = audio.Load(s_path);
        var second = audio.Load(s_path);

        Assert.Same(first, second);

        Assert.True(audio.IsLoaded(s_path));

        Assert.False(
            _content.IsLoaded<AudioData>(s_path));

        Assert.True(audio.Unload(s_path));

        Assert.False(audio.IsLoaded(s_path));

        var reloaded = audio.Load(s_path);

        Assert.NotSame(first, reloaded);
    }

    [Fact]
    public void DesktopComposition_ShutdownDoesNotDisposeContent()
    {
        using var audio = DesktopAudioComposition.Create(
            new FileAssetSource(_root),
            new DesktopAudioOptions
            {
                DataMode = DesktopAudioDataMode.ContentPipeline,
                DeviceFactory = () => new NullAudioDevice()
            },
            _content);

        Assert.NotNull(audio);

        audio.Load(s_path);

        audio.ShutdownAsync()
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(5))
            .GetAwaiter()
            .GetResult();

        var data = _content.Load<AudioData>(s_path);

        Assert.Equal(4, data.FrameCount);

        Assert.True(
            _content.Unload<AudioData>(s_path));
    }

    [Fact]
    public void DesktopComposition_LoadsAsyncThroughContentPipeline()
    {
        using var audio = DesktopAudioComposition.Create(
            new FileAssetSource(_root),
            new DesktopAudioOptions
            {
                DataMode = DesktopAudioDataMode.ContentPipeline,
                DeviceFactory = () => new NullAudioDevice()
            },
            _content);

        Assert.NotNull(audio);

        var request = audio.LoadAsync(s_path).AsTask();

        var stopwatch = Stopwatch.StartNew();

        while (!request.IsCompleted)
        {
            if (stopwatch.Elapsed >= TimeSpan.FromSeconds(5))
            {
                throw new TimeoutException(
                    "Audio content loading did not complete.");
            }

            audio.Update();

            Thread.Sleep(1);
        }

        var buffer = request.GetAwaiter().GetResult();

        Assert.Same(buffer, audio.Load(s_path));

        Assert.False(
            _content.IsLoaded<AudioData>(s_path));
    }

    [Fact]
    public void DesktopComposition_LoadsThroughContentPipeline()
    {
        using var audio = DesktopAudioComposition.Create(
            new FileAssetSource(_root),
            new DesktopAudioOptions
            {
                DataMode = DesktopAudioDataMode.ContentPipeline,
                DeviceFactory = () => new NullAudioDevice()
            },
            _content);

        Assert.NotNull(audio);

        var first = audio.Load(s_path);
        var second = audio.Load(s_path);

        Assert.Same(first, second);

        Assert.True(audio.IsLoaded(s_path));

        Assert.False(
            _content.IsLoaded<AudioData>(s_path));
    }

    public void Dispose()
    {
        try
        {
            _content.DisposeAsync()
                .AsTask()
                .GetAwaiter()
                .GetResult();
        }
        finally
        {
            Directory.Delete(
                _root,
                recursive: true);
        }
    }

    private sealed class TestDecoder : IAudioDecoder
    {
        public bool CanDecode(AssetPath path)
        {
            return Path.GetExtension(path.Value)
                .Equals(
                    ".custom",
                    StringComparison.OrdinalIgnoreCase);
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