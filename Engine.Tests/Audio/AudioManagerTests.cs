using Engine.Audio;
using Engine.Audio.Data;
using Engine.Audio.Loading;
using Engine.Core.Assets;
using System.Buffers.Binary;

namespace Engine.Tests.Audio;

public sealed class AudioManagerTests
{
    [Fact]
    public void ShutdownAsync_WaitsForPreparationWhenSourceDisposalFails()
    {
        var path = new AssetPath("test.wav");
        var pendingPath = new AssetPath("pending.wav");

        var device = new TestAudioDevice();
        var provider = new PendingDataProvider();

        using var manager = new AudioManager(provider, device);

        var buffer = manager.Load(path);

        var source = Assert.IsType<TestAudioSource>(
            manager.CreateSource(buffer));

        var request = manager.LoadAsync(pendingPath).AsTask();

        source.ThrowOnDispose = true;

        try
        {
            var shutdown = manager.ShutdownAsync().AsTask();

            Assert.False(shutdown.IsCompleted);

            Assert.True(request.IsCanceled);

            Assert.True(
                provider.Token.IsCancellationRequested);

            Assert.False(device.Disposed);

            provider.Complete();

            Assert.Throws<InvalidOperationException>(
                () => shutdown
                    .WaitAsync(TimeSpan.FromSeconds(5))
                    .GetAwaiter()
                    .GetResult());
        }
        finally
        {
            source.ThrowOnDispose = false;

            provider.Complete();
        }

        manager.ShutdownAsync()
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(5))
            .GetAwaiter()
            .GetResult();

        Assert.True(source.Disposed);
        Assert.True(device.Disposed);
    }

    [Fact]
    public void Play_DisposesSourceWhenPlaybackFails()
    {
        var path = new AssetPath("test.wav");
        var device = new TestAudioDevice
        {
            ThrowOnPlay = true
        };

        using var manager = new AudioManager(
            new InMemoryAssetSource(path, CreateTestWav()),
            device);

        var buffer = manager.Load(path);

        var exception = Assert.Throws<InvalidOperationException>(
            () => manager.Play(buffer));

        Assert.Equal("Playback failed.", exception.Message);
        Assert.NotNull(device.LastCreatedSource);
        Assert.True(device.LastCreatedSource.Disposed);
    }

    [Fact]
    public void Load_CachesBufferForSamePath()
    {
        var path =
            new AssetPath("test.wav");

        var device =
            new TestAudioDevice();

        using var manager =
            new AudioManager(
                new InMemoryAssetSource(
                    path,
                    CreateTestWav()),
                device);

        var first =
            manager.Load(path);

        var second =
            manager.Load(path);

        Assert.Same(
            first,
            second);

        Assert.Equal(
            1,
            device.CreatedBufferCount);
    }

    [Fact]
    public void Play_CreatesAndStartsSource()
    {
        var path =
            new AssetPath("test.wav");

        var device =
            new TestAudioDevice();

        using var manager =
            new AudioManager(
                new InMemoryAssetSource(
                    path,
                    CreateTestWav()),
                device);

        var buffer =
            manager.Load(path);

        using var source =
            manager.Play(buffer);

        var testSource =
            Assert.IsType<TestAudioSource>(
                source);

        Assert.True(
            testSource.Played);

        Assert.Equal(
            1,
            device.CreatedSourceCount);
    }

    [Fact]
    public void UnloadAll_RetainsBuffersWhenDisposalFails()
    {
        var firstPath = new AssetPath("first.wav");
        var secondPath = new AssetPath("second.wav");

        var assets = new InMemoryAssetSource(
            (firstPath, CreateTestWav()),
            (secondPath, CreateTestWav()));

        using var device = new TestAudioDevice();

        using var resources =
            new Engine.Audio.Resources.AudioResourceManager(
                assets,
                device);

        var first = resources.Load(firstPath);
        var second = resources.Load(secondPath);

        device.ThrowOnBufferDispose = true;

        Assert.Throws<InvalidOperationException>(
            resources.UnloadAll);

        Assert.True(resources.IsLoaded(firstPath));
        Assert.True(resources.IsLoaded(secondPath));

        Assert.Same(first, resources.Load(firstPath));
        Assert.Same(second, resources.Load(secondPath));

        device.ThrowOnBufferDispose = false;

        resources.UnloadAll();

        Assert.False(resources.IsLoaded(firstPath));
        Assert.False(resources.IsLoaded(secondPath));
    }

    [Fact]
    public void Dispose_ReleasesRemainingSources()
    {
        var path = new AssetPath("test.wav");

        var device = new TestAudioDevice();

        var assets = new InMemoryAssetSource(
            (path, CreateTestWav()));

        var manager = new AudioManager(assets, device);

        var buffer = manager.Load(path);

        var first = Assert.IsType<TestAudioSource>(
            manager.CreateSource(buffer));

        var second = Assert.IsType<TestAudioSource>(
            manager.Play(buffer));
        manager.PlayOneShot(buffer);

        var managed = Assert.IsType<TestAudioSource>(
            device.LastCreatedSource);
        manager.Dispose();
        Assert.True(managed.Disposed);
        Assert.True(first.Disposed);
        Assert.True(second.Disposed);
        Assert.True(device.Disposed);
    }

    [Fact]
    public void Update_ContinuesCleanupAndRetriesFailedSources()
    {
        var path = new AssetPath("test.wav");
        var device = new TestAudioDevice();

        using var manager = new AudioManager(
            new InMemoryAssetSource(path, CreateTestWav()),
            device);

        var buffer = manager.Load(path);

        manager.PlayOneShot(buffer);

        var first = Assert.IsType<TestAudioSource>(
            device.LastCreatedSource);

        manager.PlayOneShot(buffer);

        var second = Assert.IsType<TestAudioSource>(
            device.LastCreatedSource);

        first.Complete();
        second.Complete();

        second.ThrowOnDispose = true;

        try
        {
            var exception = Assert.Throws<AggregateException>(
                manager.Update);

            Assert.Single(exception.InnerExceptions);

            Assert.True(first.Disposed);
            Assert.False(second.Disposed);
        }
        finally
        {
            second.ThrowOnDispose = false;
        }

        manager.Update();

        Assert.True(second.Disposed);

        manager.Update();
    }

    [Fact]
    public void Dispose_DisposesLoadedBuffersBeforeDevice()
    {
        var path =
            new AssetPath("test.wav");

        var device =
            new TestAudioDevice();

        var manager =
            new AudioManager(
                new InMemoryAssetSource(
                    path,
                    CreateTestWav()),
                device);

        var buffer =
            manager.Load(path);

        var testBuffer =
            Assert.IsType<TestAudioBuffer>(
                buffer);

        manager.Dispose();

        Assert.True(
            testBuffer.Disposed);

        Assert.True(
            device.Disposed);

        Assert.Equal(
            1,
            device.BufferDisposalsBeforeDeviceDispose);
    }

    [Fact]
    public void Update_ReleasesMultipleManagedSources()
    {
        var path = new AssetPath("test.wav");
        var device = new TestAudioDevice();

        using var manager = new AudioManager(
            new InMemoryAssetSource(path, CreateTestWav()),
            device);

        var buffer = manager.Load(path);

        var sources = new List<TestAudioSource>();

        for (var i = 0; i < 100; i++)
        {
            manager.PlayOneShot(buffer);

            sources.Add(
                Assert.IsType<TestAudioSource>(
                    device.LastCreatedSource));
        }

        for (var i = 0; i < sources.Count; i += 2)
        {
            sources[i].Complete();
        }

        manager.Update();

        for (var i = 0; i < sources.Count; i++)
        {
            Assert.Equal(i % 2 == 0, sources[i].Disposed);
        }

        foreach (var source in sources)
        {
            if (!source.Disposed)
            {
                source.Complete();
            }
        }

        manager.Update();

        Assert.All(sources, source =>
            Assert.True(source.Disposed));
    }

    [Fact]
    public void Update_DoesNotDisposeManualSources()
    {
        var path = new AssetPath("test.wav");
        var device = new TestAudioDevice();

        using var manager = new AudioManager(
            new InMemoryAssetSource(path, CreateTestWav()),
            device);

        var buffer = manager.Load(path);

        using var source = Assert.IsType<TestAudioSource>(
            manager.Play(buffer));

        source.Complete();

        manager.Update();

        Assert.False(source.Disposed);
    }

    [Fact]
    public void Update_DisposesCompletedManagedSources()
    {
        var path = new AssetPath("test.wav");
        var device = new TestAudioDevice();

        using var manager = new AudioManager(
            new InMemoryAssetSource(path, CreateTestWav()),
            device);

        var buffer = manager.Load(path);

        manager.PlayOneShot(buffer);

        var source = Assert.IsType<TestAudioSource>(
            device.LastCreatedSource);

        Assert.True(source.Played);

        manager.Update();

        Assert.False(source.Disposed);

        source.Complete();

        manager.Update();

        Assert.True(source.Disposed);

        manager.Update();
    }

    [Fact]
    public void Dispose_CancelsPendingLoadsWhenSourceDisposalFails()
    {
        var path = new AssetPath("test.wav");
        var pendingPath = new AssetPath("pending.wav");

        var device = new TestAudioDevice();
        var provider = new PendingDataProvider();

        using var manager = new AudioManager(provider, device);

        var buffer = manager.Load(path);

        var source = Assert.IsType<TestAudioSource>(
            manager.CreateSource(buffer));

        var request = manager.LoadAsync(pendingPath).AsTask();

        source.ThrowOnDispose = true;

        try
        {
            Assert.Throws<InvalidOperationException>(
                manager.Dispose);

            Assert.True(request.IsCanceled);

            Assert.True(
                provider.Token.IsCancellationRequested);

            Assert.False(device.Disposed);
            Assert.False(source.Disposed);

            Assert.Throws<InvalidOperationException>(
                () => manager.Load(path));

            Assert.Throws<InvalidOperationException>(
                manager.Update);
        }
        finally
        {
            source.ThrowOnDispose = false;

            provider.Complete();
        }

        manager.Dispose();

        Assert.True(source.Disposed);
        Assert.True(device.Disposed);
    }

    private sealed class PendingDataProvider
    : IAudioDataProvider
    {
        private readonly TaskCompletionSource<AudioData> _pending =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationToken Token { get; private set; }

        public AudioData Load(AssetPath path)
        {
            return new AudioData(
                8000,
                AudioFormat.Mono8,
                new byte[8000]);
        }

        public ValueTask<AudioData> LoadAsync(
            AssetPath path,
            CancellationToken cancellationToken = default)
        {
            Token = cancellationToken;

            return new ValueTask<AudioData>(_pending.Task);
        }

        public void Complete()
        {
            _pending.TrySetResult(
                new AudioData(
                    8000,
                    AudioFormat.Mono8,
                    new byte[8000]));
        }
    }

    private static byte[] CreateTestWav()
    {
        const int sampleRate = 44100;
        const ushort channels = 1;
        const ushort bitsPerSample = 16;
        const ushort blockAlign = 2;
        const uint byteRate = sampleRate * blockAlign;

        var samples =
            new byte[]
            {
                0,
                0,
                0,
                0
            };

        var fileSize =
            44 +
            samples.Length;

        var wav =
            new byte[fileSize];

        wav[0] = (byte)'R';
        wav[1] = (byte)'I';
        wav[2] = (byte)'F';
        wav[3] = (byte)'F';

        BinaryPrimitives.WriteUInt32LittleEndian(
            wav.AsSpan(4),
            (uint)(fileSize - 8));

        wav[8] = (byte)'W';
        wav[9] = (byte)'A';
        wav[10] = (byte)'V';
        wav[11] = (byte)'E';

        wav[12] = (byte)'f';
        wav[13] = (byte)'m';
        wav[14] = (byte)'t';
        wav[15] = (byte)' ';

        BinaryPrimitives.WriteUInt32LittleEndian(
            wav.AsSpan(16),
            16);

        BinaryPrimitives.WriteUInt16LittleEndian(
            wav.AsSpan(20),
            1);

        BinaryPrimitives.WriteUInt16LittleEndian(
            wav.AsSpan(22),
            channels);

        BinaryPrimitives.WriteUInt32LittleEndian(
            wav.AsSpan(24),
            sampleRate);

        BinaryPrimitives.WriteUInt32LittleEndian(
            wav.AsSpan(28),
            byteRate);

        BinaryPrimitives.WriteUInt16LittleEndian(
            wav.AsSpan(32),
            blockAlign);

        BinaryPrimitives.WriteUInt16LittleEndian(
            wav.AsSpan(34),
            bitsPerSample);

        wav[36] = (byte)'d';
        wav[37] = (byte)'a';
        wav[38] = (byte)'t';
        wav[39] = (byte)'a';

        BinaryPrimitives.WriteUInt32LittleEndian(
            wav.AsSpan(40),
            (uint)samples.Length);

        samples.CopyTo(
            wav.AsSpan(44));

        return wav;
    }

    private sealed class InMemoryAssetSource : IAssetSource
    {
        private readonly Dictionary<AssetPath, byte[]> _assets;

        public InMemoryAssetSource(AssetPath path, byte[] data)
            : this(new[] { (Path: path, Data: data) })
        {
        }

        public InMemoryAssetSource(
            params (AssetPath Path, byte[] Data)[] assets)
        {
            _assets = assets.ToDictionary(
                asset => asset.Path,
                asset => asset.Data);
        }

        public ReadOnlyMemory<byte> Load(AssetPath path)
        {
            if (!_assets.TryGetValue(path, out var data))
            {
                throw new FileNotFoundException(
                    $"Asset '{path}' was not found.");
            }

            return data;
        }
    }

    private sealed class TestAudioDevice :
        IAudioDevice
    {
        private readonly List<TestAudioSource> _sources = [];
        private readonly List<TestAudioBuffer> _buffers = [];
        public bool ThrowOnBufferDispose { get; set; }
        public int CreatedBufferCount { get; private set; }
        public bool ThrowOnPlay { get; set; }

        public TestAudioSource? LastCreatedSource { get; private set; }
        public int CreatedSourceCount { get; private set; }

        public bool Disposed { get; private set; }

        public int BufferDisposalsBeforeDeviceDispose { get; private set; }

        public IAudioBuffer CreateBuffer(
            AudioData data)
        {
            var buffer =
                new TestAudioBuffer(
                    this);

            _buffers.Add(buffer);

            CreatedBufferCount++;

            return buffer;
        }

        public IAudioSource CreateSource(IAudioBuffer buffer)
        {
            CreatedSourceCount++;

            LastCreatedSource = new TestAudioSource(ThrowOnPlay);

            _sources.Add(LastCreatedSource);

            return LastCreatedSource;
        }
        public void ReleaseSources()
        {
            foreach (var source in _sources)
            {
                source.Dispose();
            }

            _sources.Clear();
        }
        public IAudioListener CreateListener()
        {
            return new TestAudioListener();
        }

        internal void OnBufferDisposed()
        {
            if (!Disposed)
            {
                BufferDisposalsBeforeDeviceDispose++;
            }

            if (ThrowOnBufferDispose)
            {
                throw new InvalidOperationException(
                    "Buffer disposal failed.");
            }
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    private sealed class TestAudioBuffer :
        IAudioBuffer
    {
        private readonly TestAudioDevice _device;

        public bool Disposed { get; private set; }

        public TestAudioBuffer(
            TestAudioDevice device)
        {
            _device = device;
        }

        public void Dispose()
        {
            if (Disposed)
            {
                return;
            }

            _device.OnBufferDisposed();

            Disposed = true;
        }
    }

    private sealed class TestAudioSource :
        IAudioSource
    {
        public bool ThrowOnDispose { get; set; }
        public void Complete()
        {
            State = AudioPlaybackState.Completed;
        }
        public AudioPlaybackState State { get; private set; } =
    AudioPlaybackState.Ready;
        public bool Played { get; private set; }

        private readonly bool _throwOnPlay;

        public bool Disposed { get; private set; }

        public TestAudioSource(bool throwOnPlay = false)
        {
            _throwOnPlay = throwOnPlay;
        }

        public void Play()
        {
            if (_throwOnPlay)
            {
                throw new InvalidOperationException(
                    "Playback failed.");
            }

            Played = true;
            State = AudioPlaybackState.Playing;
        }

        public void Pause()
        {
            if (State == AudioPlaybackState.Playing)
            {
                State = AudioPlaybackState.Paused;
            }
        }

        public void Stop()
        {
            State = AudioPlaybackState.Stopped;
        }

        public void Rewind()
        {
            State = AudioPlaybackState.Ready;
        }

        public void SetGain(
            float gain)
        {
        }

        public void SetPitch(
            float pitch)
        {
        }

        public void SetLooping(
            bool looping)
        {
        }

        public void SetPosition(
            Engine.Core.Math.Vector3 position)
        {
        }

        public void SetVelocity(
            Engine.Core.Math.Vector3 velocity)
        {
        }

        public void Dispose()
        {
            if (Disposed)
            {
                return;
            }

            if (ThrowOnDispose)
            {
                throw new InvalidOperationException(
                    "Source disposal failed.");
            }

            Disposed = true;
        }
    }

    [Fact]
    public void Dispose_CanBeRetriedWhenBufferDisposalFails()
    {
        var firstPath = new AssetPath("first.wav");
        var secondPath = new AssetPath("second.wav");

        var device = new TestAudioDevice
        {
            ThrowOnBufferDispose = true
        };

        var assets = new InMemoryAssetSource(
            (firstPath, CreateTestWav()),
            (secondPath, CreateTestWav()));

        var manager = new AudioManager(assets, device);

        var first = Assert.IsType<TestAudioBuffer>(
            manager.Load(firstPath));

        var second = Assert.IsType<TestAudioBuffer>(
            manager.Load(secondPath));

        Assert.Throws<InvalidOperationException>(
            () => manager.Dispose());

        Assert.False(first.Disposed);
        Assert.False(second.Disposed);
        Assert.False(device.Disposed);

        Assert.Throws<InvalidOperationException>(
            () => manager.Load(firstPath));

        device.ThrowOnBufferDispose = false;

        manager.Dispose();

        Assert.True(first.Disposed);
        Assert.True(second.Disposed);
        Assert.True(device.Disposed);

        manager.Dispose();
    }

    private sealed class TestAudioListener :
        IAudioListener
    {
        public void SetPosition(
            Engine.Core.Math.Vector3 position)
        {
        }

        public void SetVelocity(
            Engine.Core.Math.Vector3 velocity)
        {
        }

        public void SetGain(
            float gain)
        {
        }

        public void SetOrientation(
            Engine.Core.Math.Vector3 forward,
            Engine.Core.Math.Vector3 up)
        {
        }

        public void Dispose()
        {
        }
    }
}