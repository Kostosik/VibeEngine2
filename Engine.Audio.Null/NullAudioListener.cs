using Engine.Core.Math;

namespace Engine.Audio.Null;

internal sealed class NullAudioListener : IAudioListener
{
    private readonly NullAudioDevice _device;

    private bool _disposed;

    internal NullAudioListener(NullAudioDevice device)
    {
        _device = device;
    }

    public void SetPosition(Vector3 position)
    {
        EnsureOperational();
    }

    public void SetVelocity(Vector3 velocity)
    {
        EnsureOperational();
    }

    public void SetGain(float gain)
    {
        EnsureOperational();

        if (!float.IsFinite(gain) || gain < 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(gain));
        }
    }

    public void SetOrientation(Vector3 forward, Vector3 up)
    {
        EnsureOperational();
    }

    private void EnsureOperational()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _device.EnsureOperational();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _device.ValidateExecutionContext();

        _device.UnregisterListener(this);

        _disposed = true;
    }
}