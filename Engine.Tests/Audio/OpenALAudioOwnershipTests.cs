using Engine.Audio.OpenAL;
using Engine.Audio;

namespace Engine.Tests.Audio;

public sealed class OpenALAudioOwnershipTests
{
    [Fact]
    public void Source_PreservesPlaybackStateTransitions()
    {
        using var device = new OpenALAudioDevice();

        using var firstBuffer = device.CreateBuffer(
            new Engine.Audio.Data.AudioData(
                44100,
                Engine.Audio.Data.AudioFormat.Mono16,
                new byte[2]));

        using var secondBuffer = device.CreateBuffer(
            new Engine.Audio.Data.AudioData(
                44100,
                Engine.Audio.Data.AudioFormat.Mono16,
                new byte[2]));

        using var source = Assert.IsType<OpenALAudioSource>(
            device.CreateSource(firstBuffer));

        Assert.Equal(AudioPlaybackState.Ready, source.State);

        source.Stop();

        Assert.Equal(AudioPlaybackState.Stopped, source.State);

        source.Rewind();

        Assert.Equal(AudioPlaybackState.Ready, source.State);

        source.SetLooping(true);
        source.Play();

        Assert.Equal(AudioPlaybackState.Playing, source.State);

        source.Pause();

        Assert.Equal(AudioPlaybackState.Paused, source.State);

        source.Play();

        Assert.Equal(AudioPlaybackState.Playing, source.State);

        source.Stop();

        Assert.Equal(AudioPlaybackState.Stopped, source.State);

        source.SetBuffer(secondBuffer);

        Assert.Equal(AudioPlaybackState.Ready, source.State);

        source.Stop();
        source.ClearBuffer();

        Assert.Equal(AudioPlaybackState.Ready, source.State);

        Assert.Throws<InvalidOperationException>(
            source.Play);
    }

    [Fact]
    public void Dispose_ReleasesRemainingResources()
    {
        using var device = new OpenALAudioDevice();

        using var buffer = device.CreateBuffer(
            new Engine.Audio.Data.AudioData(
                44100,
                Engine.Audio.Data.AudioFormat.Mono16,
                new byte[2]));

        using var first = device.CreateSource(buffer);
        using var second = device.CreateSource(buffer);

        using var listener = device.CreateListener();

        device.Dispose();

        Assert.True(device.IsDisposed);

        Assert.Throws<ObjectDisposedException>(
            () => first.Play());

        Assert.Throws<ObjectDisposedException>(
            () => second.Play());

        Assert.Throws<ObjectDisposedException>(
            () => listener.SetGain(1.0f));

        first.Dispose();
        second.Dispose();
        listener.Dispose();
        buffer.Dispose();

        device.Dispose();
    }

    [Fact]
    public void Buffer_CannotBeDisposedWhileReferenced()
    {
        using var device = new OpenALAudioDevice();

        using var buffer = device.CreateBuffer(
            new Engine.Audio.Data.AudioData(
                44100,
                Engine.Audio.Data.AudioFormat.Mono16,
                new byte[2]));

        using var first = device.CreateSource(buffer);
        using var second = device.CreateSource(buffer);

        Assert.Throws<InvalidOperationException>(
            buffer.Dispose);

        first.Dispose();

        Assert.Throws<InvalidOperationException>(
            buffer.Dispose);

        second.Dispose();

        buffer.Dispose();
    }

    [Fact]
    public void ChildResources_RejectHandlesAfterDeviceIsDisposed()
    {
        var device = new OpenALAudioDevice();

        var buffer = Assert.IsType<OpenALAudioBuffer>(
            device.CreateBuffer(
                new Engine.Audio.Data.AudioData(
                    44100,
                    Engine.Audio.Data.AudioFormat.Mono16,
                    new byte[2])));

        var source = Assert.IsType<OpenALAudioSource>(
            device.CreateSource(buffer));

        try
        {
            device.Dispose();

            Assert.Throws<ObjectDisposedException>(
                () => _ = buffer.Handle);

            Assert.Throws<ObjectDisposedException>(
                () => _ = source.Handle);
        }
        finally
        {
            source.Dispose();
            buffer.Dispose();
            device.Dispose();
        }
    }

    [Fact]
    public void CreateSource_RejectsBufferFromAnotherDevice()
    {
        using var firstDevice =
            new OpenALAudioDevice();

        using var secondDevice =
            new OpenALAudioDevice();

        var buffer =
            firstDevice.CreateBuffer(
                new Engine.Audio.Data.AudioData(
                    44100,
                    Engine.Audio.Data.AudioFormat.Mono16,
                    new byte[2]));

        Assert.Throws<ArgumentException>(
            () =>
                secondDevice.CreateSource(
                    buffer));
    }
}