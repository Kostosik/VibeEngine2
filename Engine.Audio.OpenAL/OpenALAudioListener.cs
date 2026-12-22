using Silk.NET.OpenAL;

namespace Engine.Audio.OpenAL;

public sealed class OpenALAudioListener : IAudioListener
{
    private readonly OpenALAudioDevice _device;

    private bool _disposed;

    public OpenALAudioListener(OpenALAudioDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        _device = device;
        _device.ThrowIfDisposed();
        _device.EnsureOwnerThread();

        _device.RegisterListener(this);
    }

    public void SetPosition(Engine.Core.Math.Vector3 position)
    {
        ThrowIfDisposed();

        ValidateVector(position, nameof(position));

        var value = new System.Numerics.Vector3(
            position.X,
            position.Y,
            position.Z);
        using var operation = _device.EnterOperation();
        var al = _device.BeginOperation("Set listener position");

        al.SetListenerProperty(
            ListenerVector3.Position,
            value);

        _device.EndOperation("Set listener position");
    }

    public void SetVelocity(Engine.Core.Math.Vector3 velocity)
    {
        ThrowIfDisposed();

        ValidateVector(velocity, nameof(velocity));

        var value = new System.Numerics.Vector3(
            velocity.X,
            velocity.Y,
            velocity.Z);
        using var operation = _device.EnterOperation();
        var al = _device.BeginOperation("Set listener velocity");

        al.SetListenerProperty(
            ListenerVector3.Velocity,
            value);

        _device.EndOperation("Set listener velocity");
    }

    public void SetGain(float gain)
    {
        ThrowIfDisposed();

        if (!float.IsFinite(gain) || gain < 0.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(gain));
        }

        using var operation =
            _device.BeginOperation("Set listener gain");

        operation.Api.SetListenerProperty(
            ListenerFloat.Gain,
            gain);

        operation.CheckError();
    }

    public void SetOrientation(
        Engine.Core.Math.Vector3 forward,
        Engine.Core.Math.Vector3 up)
    {
        ThrowIfDisposed();

        ValidateVector(forward, nameof(forward));
        ValidateVector(up, nameof(up));

        Span<float> orientation =
        [
            forward.X,
        forward.Y,
        forward.Z,
        up.X,
        up.Y,
        up.Z
        ];
        using var operation = _device.EnterOperation();
        var al = _device.BeginOperation(
            "Set listener orientation");

        unsafe
        {
            fixed (float* orientationPtr = orientation)
            {
                al.SetListenerProperty(
                    ListenerFloatArray.Orientation,
                    orientationPtr);
            }
        }

        _device.EndOperation("Set listener orientation");
    }

    private static void ValidateVector(
    Engine.Core.Math.Vector3 value,
    string parameterName)
    {
        if (!float.IsFinite(value.X) ||
            !float.IsFinite(value.Y) ||
            !float.IsFinite(value.Z))
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                "Vector components must be finite.");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _device.EnsureOwnerThread();

        _disposed = true;

        _device.UnregisterListener(this);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _device.ThrowIfDisposed();
        _device.EnsureOwnerThread();
    }
}