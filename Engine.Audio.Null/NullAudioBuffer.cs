using Engine.Audio.Data;

namespace Engine.Audio.Null;

internal sealed class NullAudioBuffer : IAudioBuffer
{
    private readonly NullAudioDevice _device;

    private int _referenceCount;
    private bool _disposed;

    internal double DurationSeconds { get; }

    internal NullAudioBuffer(
        NullAudioDevice device,
        AudioData data)
    {
        _device = device;

        DurationSeconds =
            (double)data.FrameCount / data.SampleRate;
    }

    internal bool BelongsTo(NullAudioDevice device)
    {
        return ReferenceEquals(_device, device);
    }

    internal void AcquireReference()
    {
        _device.EnsureOperational();

        ObjectDisposedException.ThrowIf(_disposed, this);

        checked
        {
            _referenceCount++;
        }
    }

    internal void ReleaseReference()
    {
        _device.ValidateExecutionContext();

        if (_referenceCount <= 0)
        {
            throw new InvalidOperationException(
                "Audio buffer has no active references.");
        }

        _referenceCount--;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _device.ValidateExecutionContext();

        if (_referenceCount > 0)
        {
            throw new InvalidOperationException(
                "Cannot dispose an audio buffer " +
                "while it is referenced by audio sources.");
        }

        _disposed = true;

        _device.UnregisterBuffer(this);
    }
}