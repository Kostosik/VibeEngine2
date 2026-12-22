using Engine.Audio;
using Engine.Audio.Data;
using Engine.Audio.Null;
using Xunit;

namespace Engine.Tests.Audio;

public sealed class NullAudioDeviceTests
{
    [Fact]
    public void Capabilities_ReportNoPhysicalOutput()
    {
        using var device = new NullAudioDevice();

        Assert.Equal(
            AudioCapabilities.None,
            device.Capabilities);
    }

    [Fact]
    public void Source_CompletesAfterBufferDuration()
    {
        var clock = new ManualTimeProvider();

        using var device = new NullAudioDevice(clock);
        using var buffer = CreateBuffer(device);
        using var source = device.CreateSource(buffer);

        Assert.Equal(AudioPlaybackState.Ready, source.State);

        source.Play();

        clock.Advance(TimeSpan.FromMilliseconds(500));

        Assert.Equal(AudioPlaybackState.Playing, source.State);

        clock.Advance(TimeSpan.FromMilliseconds(500));

        Assert.Equal(AudioPlaybackState.Completed, source.State);
    }

    [Fact]
    public void Source_PreservesPlaybackStateTransitions()
    {
        var clock = new ManualTimeProvider();

        using var device = new NullAudioDevice(clock);
        using var buffer = CreateBuffer(device);
        using var source = device.CreateSource(buffer);

        source.Play();

        clock.Advance(TimeSpan.FromMilliseconds(500));

        source.Pause();

        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(AudioPlaybackState.Paused, source.State);

        source.Play();

        clock.Advance(TimeSpan.FromMilliseconds(500));

        Assert.Equal(AudioPlaybackState.Completed, source.State);

        source.Play();

        Assert.Equal(AudioPlaybackState.Playing, source.State);

        source.Stop();

        Assert.Equal(AudioPlaybackState.Stopped, source.State);

        source.Rewind();

        Assert.Equal(AudioPlaybackState.Ready, source.State);
    }

    [Fact]
    public void Source_AccountsForPitchChanges()
    {
        var clock = new ManualTimeProvider();

        using var device = new NullAudioDevice(clock);
        using var buffer = CreateBuffer(device);
        using var source = device.CreateSource(buffer);

        source.Play();

        clock.Advance(TimeSpan.FromMilliseconds(500));

        source.SetPitch(2f);

        clock.Advance(TimeSpan.FromMilliseconds(125));

        Assert.Equal(AudioPlaybackState.Playing, source.State);

        clock.Advance(TimeSpan.FromMilliseconds(125));

        Assert.Equal(AudioPlaybackState.Completed, source.State);
    }

    [Fact]
    public void Source_LoopsUntilLoopingIsDisabled()
    {
        var clock = new ManualTimeProvider();

        using var device = new NullAudioDevice(clock);
        using var buffer = CreateBuffer(device);
        using var source = device.CreateSource(buffer);

        source.SetLooping(true);
        source.Play();

        clock.Advance(TimeSpan.FromSeconds(10.5));

        Assert.Equal(AudioPlaybackState.Playing, source.State);

        source.SetLooping(false);

        clock.Advance(TimeSpan.FromMilliseconds(500));

        Assert.Equal(AudioPlaybackState.Completed, source.State);
    }

    [Fact]
    public void CreateSource_RejectsBufferFromAnotherDevice()
    {
        using var first = new NullAudioDevice();
        using var second = new NullAudioDevice();

        using var buffer = CreateBuffer(first);

        Assert.Throws<ArgumentException>(
            () => second.CreateSource(buffer));
    }

    [Fact]
    public void Buffer_CannotBeDisposedWhileReferenced()
    {
        using var device = new NullAudioDevice();
        using var buffer = CreateBuffer(device);

        using var first = device.CreateSource(buffer);
        using var second = device.CreateSource(buffer);

        Assert.Throws<InvalidOperationException>(
            () => buffer.Dispose());

        first.Dispose();

        Assert.Throws<InvalidOperationException>(
            () => buffer.Dispose());

        second.Dispose();

        buffer.Dispose();
    }

    [Fact]
    public void Dispose_ReleasesRemainingResources()
    {
        using var device = new NullAudioDevice();

        using var buffer = CreateBuffer(device);
        using var source = device.CreateSource(buffer);
        using var listener = device.CreateListener();

        source.Play();

        device.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () => source.Play());

        Assert.Throws<ObjectDisposedException>(
            () => listener.SetGain(1f));

        Assert.Throws<ObjectDisposedException>(
            () => CreateBuffer(device));

        device.Dispose();
    }

    [Fact]
    public void ReleaseSources_PreservesBuffersAndDevice()
    {
        using var device = new NullAudioDevice();
        using var buffer = CreateBuffer(device);

        using var first = device.CreateSource(buffer);

        device.ReleaseSources();

        Assert.Throws<ObjectDisposedException>(
            () => first.Play());

        using var second = device.CreateSource(buffer);

        Assert.Equal(AudioPlaybackState.Ready, second.State);
    }

    private static IAudioBuffer CreateBuffer(
        IAudioDevice device)
    {
        return device.CreateBuffer(
            new AudioData(
                8000,
                AudioFormat.Mono8,
                new byte[8000]));
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency =>
            TimeSpan.TicksPerSecond;

        public override long GetTimestamp()
        {
            return _timestamp;
        }

        public void Advance(TimeSpan duration)
        {
            _timestamp += duration.Ticks;
        }
    }
}