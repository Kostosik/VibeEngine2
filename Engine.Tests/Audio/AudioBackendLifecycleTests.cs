using Engine.Audio;
using Engine.Audio.Data;
using Engine.Audio.Null;
using Engine.Audio.OpenAL;
using Engine.Core.Assets;

namespace Engine.Tests.Audio;

public sealed class AudioBackendLifecycleTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Device_CanBeRecreatedAfterDisposal(
        bool useOpenAL)
    {
        using var firstDevice = CreateDevice(useOpenAL);

        using var firstBuffer =
            firstDevice.CreateBuffer(CreateAudioData());

        using var firstSource =
            firstDevice.CreateSource(firstBuffer);

        firstSource.SetLooping(true);
        firstSource.Play();

        firstDevice.Dispose();

        using var secondDevice = CreateDevice(useOpenAL);

        using var secondBuffer =
            secondDevice.CreateBuffer(CreateAudioData());

        using var secondSource =
            secondDevice.CreateSource(secondBuffer);

        Assert.Throws<ObjectDisposedException>(
            () => firstSource.Play());

        Assert.Throws<ArgumentException>(
            () => secondDevice.CreateSource(firstBuffer));

        secondSource.SetLooping(true);
        secondSource.Play();

        Assert.Equal(
            AudioPlaybackState.Playing,
            secondSource.State);

        secondSource.Stop();

        Assert.Equal(
            AudioPlaybackState.Stopped,
            secondSource.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Manager_CanBeRecreatedAfterDisposal(
        bool useOpenAL)
    {
        var assets = new TestAssetSource();

        using var firstManager = new AudioManager(
            assets,
            CreateDevice(useOpenAL));

        using var firstListener =
            firstManager.CreateListener();

        firstManager.Dispose();

        using var secondManager = new AudioManager(
            assets,
            CreateDevice(useOpenAL));

        using var secondListener =
            secondManager.CreateListener();

        Assert.Throws<ObjectDisposedException>(
            () => firstManager.Update());

        Assert.Throws<ObjectDisposedException>(
            () => firstListener.SetGain(1f));

        secondListener.SetGain(0.5f);

        secondManager.Update();

        var expectedCapabilities = useOpenAL
            ? AudioCapabilities.AudioOutput |
              AudioCapabilities.SpatialAudio
            : AudioCapabilities.None;

        Assert.Equal(
            expectedCapabilities,
            secondManager.Capabilities);
    }

    private static IAudioDevice CreateDevice(
        bool useOpenAL)
    {
        return useOpenAL
            ? new OpenALAudioDevice()
            : new NullAudioDevice();
    }

    private static AudioData CreateAudioData()
    {
        return new AudioData(
            8000,
            AudioFormat.Mono8,
            new byte[8000]);
    }

    private sealed class TestAssetSource : IAssetSource
    {
        public ReadOnlyMemory<byte> Load(AssetPath path)
        {
            throw new NotSupportedException();
        }
    }
}