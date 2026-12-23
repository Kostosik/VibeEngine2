using Engine.Audio;
using Engine.Audio.Data;
using Engine.Audio.Loading;
using Engine.Audio.Null;
using Engine.Core.Assets;
using System.Diagnostics;
using Engine.Audio.Resources;

namespace Engine.Tests.Audio;

public sealed class AudioAsyncLoadingTests
{
    private static readonly AssetPath s_path =
        new("test.wav");

    [Fact]
    public void ResourceManager_ShutdownAsync_WaitsForDirectPreparation()
    {
        var provider = new TestDataProvider();

        using var device = new NullAudioDevice();

        using IAudioResourceManager resources =
            new AudioResourceManager(provider, device);

        var preparation = resources
            .PrepareAsync(s_path)
            .AsTask();

        var shutdown = resources
            .ShutdownAsync()
            .AsTask();

        Assert.False(shutdown.IsCompleted);

        Assert.Throws<ObjectDisposedException>(
            () =>
            {
                _ = resources.PrepareAsync(s_path);
            });

        Assert.True(
            SpinWait.SpinUntil(
                () => provider.LastToken.IsCancellationRequested,
                TimeSpan.FromSeconds(5)));

        provider.Complete();

        Assert.ThrowsAny<OperationCanceledException>(
            () => preparation
                .WaitAsync(TimeSpan.FromSeconds(5))
                .GetAwaiter()
                .GetResult());

        shutdown
            .WaitAsync(TimeSpan.FromSeconds(5))
            .GetAwaiter()
            .GetResult();

        Assert.True(
            resources.ShutdownAsync().IsCompletedSuccessfully);

        // Ресурсный менеджер не владеет устройством.
        using var buffer = device.CreateBuffer(
            new AudioData(
                8000,
                AudioFormat.Mono8,
                new byte[8000]));
    }

    [Fact]
    public void ShutdownAsync_RejectsNewLoads()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        var request = audio.LoadAsync(s_path).AsTask();

        var shutdown = audio.ShutdownAsync().AsTask();

        Assert.Throws<ObjectDisposedException>(
            () => audio.Load(s_path));

        Assert.Throws<ObjectDisposedException>(
            () =>
            {
                _ = audio.LoadAsync(s_path);
            });

        Assert.Equal(1, provider.AsyncLoadCount);
        Assert.Equal(0, provider.SyncLoadCount);

        AssertCancelled(request);

        provider.Complete();

        shutdown.WaitAsync(TimeSpan.FromSeconds(5))
            .GetAwaiter()
            .GetResult();
    }

    [Fact]
    public void ShutdownAsync_CanCompleteAfterDispose()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        var request = audio.LoadAsync(s_path).AsTask();

        audio.Dispose();

        AssertCancelled(request);

        var shutdown = audio.ShutdownAsync().AsTask();

        Assert.False(shutdown.IsCompleted);

        provider.Complete();

        shutdown.WaitAsync(TimeSpan.FromSeconds(5))
            .GetAwaiter()
            .GetResult();

        Assert.True(shutdown.IsCompletedSuccessfully);

        Assert.True(
            audio.ShutdownAsync().IsCompletedSuccessfully);
    }

    [Fact]
    public void ShutdownAsync_WaitsForUnloadedPreparation()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        var request = audio.LoadAsync(s_path).AsTask();

        Assert.True(audio.Unload(s_path));

        AssertCancelled(request);

        var shutdown = audio.ShutdownAsync().AsTask();

        Assert.False(shutdown.IsCompleted);

        provider.Complete();

        shutdown.WaitAsync(TimeSpan.FromSeconds(5))
            .GetAwaiter()
            .GetResult();

        Assert.True(shutdown.IsCompletedSuccessfully);
    }

    [Fact]
    public void ShutdownAsync_WaitsForPendingPreparation()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        var request = audio.LoadAsync(s_path).AsTask();

        var shutdown = audio.ShutdownAsync().AsTask();

        AssertCancelled(request);

        Assert.False(shutdown.IsCompleted);

        provider.Complete();

        shutdown.WaitAsync(TimeSpan.FromSeconds(5))
            .GetAwaiter()
            .GetResult();

        Assert.True(
            provider.LastToken.IsCancellationRequested);

        Assert.True(shutdown.IsCompletedSuccessfully);
    }

    [Fact]
    public void UnloadAll_ReleasesLoadedAndPendingResources()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        var loadedPath = new AssetPath("loaded.wav");
        var pendingPath = new AssetPath("pending.wav");

        var buffer = audio.Load(loadedPath);

        var request = audio.LoadAsync(pendingPath).AsTask();

        Assert.True(audio.IsLoaded(loadedPath));
        Assert.False(audio.IsLoaded(pendingPath));

        audio.UnloadAll();

        AssertCancelled(request);

        Assert.True(
            provider.LastToken.IsCancellationRequested);

        Assert.False(audio.IsLoaded(loadedPath));
        Assert.False(audio.IsLoaded(pendingPath));

        provider.Complete();

        audio.Update();

        Assert.False(audio.IsLoaded(pendingPath));

        var reloaded = audio.Load(loadedPath);

        Assert.NotSame(buffer, reloaded);
        Assert.Equal(2, provider.SyncLoadCount);
    }

    [Fact]
    public void Unload_RetainsBufferWhileSourceExists()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        var buffer = audio.Load(s_path);

        using (var source = audio.CreateSource(buffer))
        {
            Assert.Throws<InvalidOperationException>(
                () => audio.Unload(s_path));

            Assert.True(audio.IsLoaded(s_path));

            Assert.True(audio.TryGet(s_path, out var existing));
            Assert.Same(buffer, existing);
        }

        Assert.True(audio.Unload(s_path));

        Assert.False(audio.IsLoaded(s_path));
        Assert.False(audio.TryGet(s_path, out _));
        Assert.False(audio.Unload(s_path));

        var reloaded = audio.Load(s_path);

        Assert.NotSame(buffer, reloaded);
        Assert.Equal(2, provider.SyncLoadCount);
    }

    [Fact]
    public void ResourceQueries_DoNotInitiateLoading()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        Assert.False(audio.IsLoaded(s_path));
        Assert.False(audio.TryGet(s_path, out _));

        Assert.Equal(0, provider.SyncLoadCount);
        Assert.Equal(0, provider.AsyncLoadCount);

        var request = audio.LoadAsync(s_path).AsTask();

        Assert.False(audio.IsLoaded(s_path));
        Assert.False(audio.TryGet(s_path, out _));

        provider.Complete();

        UpdateUntilCompleted(audio, request);

        Assert.True(audio.IsLoaded(s_path));
        Assert.True(audio.TryGet(s_path, out var buffer));

        Assert.Same(GetResult(request), buffer);

        Assert.Equal(0, provider.SyncLoadCount);
        Assert.Equal(1, provider.AsyncLoadCount);
    }

    [Fact]
    public void LoadAsync_CreatesBufferDuringUpdate()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        var request = audio.LoadAsync(s_path).AsTask();

        Assert.False(request.IsCompleted);

        provider.Complete();

        Assert.False(request.IsCompleted);

        UpdateUntilCompleted(audio, request);

        Assert.True(request.IsCompletedSuccessfully);

        var buffer = GetResult(request);

        Assert.Same(buffer, audio.Load(s_path));
        Assert.Equal(1, provider.AsyncLoadCount);
        Assert.Equal(0, provider.SyncLoadCount);
    }

    [Fact]
    public void LoadAsync_DeduplicatesRequests()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        var first = audio.LoadAsync(s_path).AsTask();
        var second = audio.LoadAsync(s_path).AsTask();
        var preload = audio.PreloadAsync(s_path).AsTask();

        Assert.Equal(1, provider.AsyncLoadCount);

        provider.Complete();
        UpdateUntilCompleted(audio, first);
        audio.Update();

        var buffer = GetResult(first);

        Assert.Same(buffer, GetResult(second));

        preload.WaitAsync(TimeSpan.FromSeconds(5))
            .GetAwaiter()
            .GetResult();

        Assert.Same(buffer, audio.Load(s_path));
        Assert.Equal(0, provider.SyncLoadCount);
    }

    [Fact]
    public void LoadAsync_CancelsOnlyRequestedWaiter()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        using var cancellation =
            new CancellationTokenSource();

        var first = audio.LoadAsync(
            s_path, cancellation.Token).AsTask();

        var second = audio.LoadAsync(s_path).AsTask();

        cancellation.Cancel();

        AssertCancelled(first);

        audio.Update();

        Assert.False(
            provider.LastToken.IsCancellationRequested);

        provider.Complete();
        UpdateUntilCompleted(audio, second);
        audio.Update();

        Assert.Same(
            GetResult(second),
            audio.Load(s_path));

        Assert.Equal(1, provider.AsyncLoadCount);
    }

    [Fact]
    public void LoadAsync_CancelsAbandonedPreparation()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        using var cancellation =
            new CancellationTokenSource();

        var request = audio.LoadAsync(
            s_path, cancellation.Token).AsTask();

        cancellation.Cancel();

        AssertCancelled(request);

        audio.Update();

        Assert.True(
            provider.LastToken.IsCancellationRequested);

        provider.Complete();

        audio.Update();

        audio.Load(s_path);

        Assert.Equal(1, provider.SyncLoadCount);
    }

    [Fact]
    public void LoadAsync_CanRetryAfterFailure()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        var first = audio.LoadAsync(s_path).AsTask();

        provider.Fail(
            new InvalidDataException("Invalid audio data."));
        UpdateUntilCompleted(audio, first);
        audio.Update();

        Assert.Throws<InvalidDataException>(
            () => GetResult(first));

        var second = audio.LoadAsync(s_path).AsTask();

        Assert.Equal(2, provider.AsyncLoadCount);

        provider.Complete();
        UpdateUntilCompleted(audio, second);
        audio.Update();

        Assert.Same(
            GetResult(second),
            audio.Load(s_path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Load_SharesBufferWithPendingAsyncRequest(
     bool preparationCompleted)
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        var request = audio.LoadAsync(s_path).AsTask();

        if (preparationCompleted)
        {
            provider.Complete();

            UpdateUntilCompleted(audio, request);
        }

        var buffer = audio.Load(s_path);

        Assert.Same(buffer, GetResult(request));

        Assert.Equal(1, provider.AsyncLoadCount);

        Assert.Equal(
            preparationCompleted ? 0 : 1,
            provider.SyncLoadCount);

        if (!preparationCompleted)
        {
            provider.Complete();
        }

        audio.Update();

        Assert.Same(buffer, audio.Load(s_path));
    }

    [Fact]
    public void Dispose_CancelsPendingRequests()
    {
        var provider = new TestDataProvider();

        using var audio = new AudioManager(
            provider, new NullAudioDevice());

        var request = audio.LoadAsync(s_path).AsTask();

        audio.Dispose();

        AssertCancelled(request);

        Assert.True(
            provider.LastToken.IsCancellationRequested);

        provider.Complete();
    }
    private static void UpdateUntilCompleted(
    AudioManager audio,
    Task task)
    {
        var stopwatch = Stopwatch.StartNew();

        while (!task.IsCompleted)
        {
            if (stopwatch.Elapsed >= TimeSpan.FromSeconds(5))
            {
                throw new TimeoutException(
                    "Audio loading did not complete during updates.");
            }

            audio.Update();

            Thread.Sleep(1);
        }
    }
    private static IAudioBuffer GetResult(
        Task<IAudioBuffer> task)
    {
        return task
            .WaitAsync(TimeSpan.FromSeconds(5))
            .GetAwaiter()
            .GetResult();
    }

    private static void AssertCancelled(
        Task<IAudioBuffer> task)
    {
        Assert.ThrowsAny<OperationCanceledException>(
            () => GetResult(task));
    }

    private sealed class TestDataProvider
        : IAudioDataProvider
    {
        private TaskCompletionSource<AudioData>? _pending;

        public int SyncLoadCount { get; private set; }

        public int AsyncLoadCount { get; private set; }

        public CancellationToken LastToken
        {
            get;
            private set;
        }

        public AudioData Load(AssetPath path)
        {
            SyncLoadCount++;

            return CreateData();
        }

        public ValueTask<AudioData> LoadAsync(
            AssetPath path,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            AsyncLoadCount++;

            LastToken = cancellationToken;

            _pending = new TaskCompletionSource<AudioData>();

            return new ValueTask<AudioData>(_pending.Task);
        }

        public void Complete()
        {
            _pending!.SetResult(CreateData());
        }

        public void Fail(Exception exception)
        {
            _pending!.SetException(exception);
        }

        private static AudioData CreateData()
        {
            return new AudioData(
                8000,
                AudioFormat.Mono8,
                new byte[8000]);
        }
    }
}