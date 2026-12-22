using Engine.Core.Math;
using Silk.NET.OpenAL;

namespace Engine.Audio.OpenAL;

public sealed class OpenALAudioSource : IAudioSource
{
    private readonly OpenALAudioDevice _device;
    private OpenALAudioBuffer? _buffer;
    private uint _handle;
    private bool _disposed;
    private AudioPlaybackState _state =
    AudioPlaybackState.Ready;

    public AudioPlaybackState State
    {
        get
        {
            ThrowIfDisposed();

            using var operation =
                _device.BeginOperation("Get source state");

            operation.Api.GetSourceProperty(
                _handle,
                GetSourceInteger.SourceState,
                out int nativeState);

            operation.CheckError();
       

        _state = (SourceState)nativeState switch
            {
                SourceState.Initial =>
                    AudioPlaybackState.Ready,

                SourceState.Playing =>
                    AudioPlaybackState.Playing,

                SourceState.Paused =>
                    AudioPlaybackState.Paused,

                SourceState.Stopped =>
                    _state == AudioPlaybackState.Playing ||
                    _state == AudioPlaybackState.Completed
                        ? AudioPlaybackState.Completed
                        : AudioPlaybackState.Stopped,

                _ => throw new InvalidOperationException(
                    $"Unknown OpenAL source state: {nativeState}.")
            };

            return _state;
        }
    }

    public uint Handle
    {
        get
        {
            ThrowIfDisposed();
            _device.ThrowIfDisposed();

            return _handle;
        }
    }

    public OpenALAudioSource(
    OpenALAudioDevice device,
    IAudioBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(buffer);

        _device = device;
        _device.ThrowIfDisposed();
        _device.EnsureOwnerThread();

        var openALBuffer = ValidateBuffer(buffer);

        _device.RegisterSource(this);

        try
        {
            openALBuffer.AcquireReference();

            _buffer = openALBuffer;

            using (var operation =
                _device.BeginOperation("Create source"))
            {
                _handle = operation.Api.GenSource();

                operation.CheckError();
            }

            if (_handle == 0)
            {
                throw new InvalidOperationException(
                    "Failed to create OpenAL audio source.");
            }

            using (var operation =
                _device.BeginOperation("Bind source buffer"))
            {
                operation.Api.SetSourceProperty(
                    _handle,
                    SourceInteger.Buffer,
                    openALBuffer.Handle);

                operation.CheckError();
            }
        }
        catch (Exception initializationException)
        {
            try
            {
                Dispose();
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    "Failed to initialize and dispose OpenAL source.",
                    initializationException,
                    cleanupException);
            }

            throw;
        }
    }
    public void SetBuffer(IAudioBuffer buffer)
    {
        ThrowIfDisposed();

        var newBuffer = ValidateBuffer(buffer);

        if (ReferenceEquals(_buffer, newBuffer))
        {
            return;
        }

        EnsureBufferCanBeChanged();

        newBuffer.AcquireReference();

        try
        {
            using var operation = _device.EnterOperation();
            var al = _device.BeginOperation("Replace source buffer");

            al.SetSourceProperty(
                _handle,
                SourceInteger.Buffer,
                newBuffer.Handle);

            _device.EndOperation("Replace source buffer");
        }
        catch
        {
            newBuffer.ReleaseReference();
            throw;
        }

        var previousBuffer = _buffer;

        _buffer = newBuffer;

        previousBuffer?.ReleaseReference();
    }

    private void EnsureBufferCanBeChanged()
    {
        var state = State;

        if (state is AudioPlaybackState.Playing
            or AudioPlaybackState.Paused)
        {
            throw new InvalidOperationException(
                "Cannot change the buffer of an active audio source.");
        }
    }

    private OpenALAudioBuffer ValidateBuffer(
    IAudioBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        if (buffer is not OpenALAudioBuffer openALBuffer)
        {
            throw new ArgumentException(
                "Audio buffer must belong to the OpenAL audio backend.",
                nameof(buffer));
        }

        if (!openALBuffer.BelongsTo(_device))
        {
            throw new ArgumentException(
                "Audio buffer must belong to the same audio device.",
                nameof(buffer));
        }

        return openALBuffer;
    }

    public void ClearBuffer()
    {
        ThrowIfDisposed();

        if (_buffer is null)
        {
            return;
        }

        EnsureBufferCanBeChanged();
        using var operation = _device.EnterOperation();
        var al = _device.BeginOperation("Clear source buffer");

        al.SetSourceProperty(
            _handle,
            SourceInteger.Buffer,
            0);

        _device.EndOperation("Clear source buffer");

        var previousBuffer = _buffer;

        _buffer = null;

        previousBuffer.ReleaseReference();
    }

    public void Play()
    {
        ThrowIfDisposed();

        if (_buffer is null)
        {
            throw new InvalidOperationException(
                "Audio source has no assigned buffer.");
        }

        using var operation = _device.BeginOperation("Play source");

        operation.Api.SourcePlay(_handle);

        operation.CheckError();

        _state = AudioPlaybackState.Playing;
    }

    public void Pause()
    {
        ThrowIfDisposed();

        if (State != AudioPlaybackState.Playing)
        {
            return;
        }
        using var operation = _device.EnterOperation();
        var al = _device.BeginOperation("Pause source");

        al.SourcePause(_handle);

        _device.EndOperation("Pause source");

        _ = State;
    }

    public void Stop()
    {
        ThrowIfDisposed();
        using var operation = _device.EnterOperation();
        var al = _device.BeginOperation("Stop source");

        al.SourceStop(_handle);

        _device.EndOperation("Stop source");

        _state = AudioPlaybackState.Stopped;
    }

    public void Rewind()
    {
        ThrowIfDisposed();
        using var operation = _device.EnterOperation();
        var al = _device.BeginOperation("Rewind source");

        al.SourceRewind(_handle);

        _device.EndOperation("Rewind source");

        _state = AudioPlaybackState.Ready;
    }

    public void SetGain(float gain)
    {
        ThrowIfDisposed();

        if (!float.IsFinite(gain) || gain < 0.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(gain),
                "Gain must be finite and non-negative.");
        }
        using var operation = _device.EnterOperation();
        var al = _device.BeginOperation("Set source gain");

        al.SetSourceProperty(
            _handle,
            SourceFloat.Gain,
            gain);

        _device.EndOperation("Set source gain");
    }

    public void SetPitch(float pitch)
    {
        ThrowIfDisposed();

        if (!float.IsFinite(pitch) || pitch <= 0.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pitch),
                "Pitch must be finite and greater than zero.");
        }
        using var operation = _device.EnterOperation();
        var al = _device.BeginOperation("Set source pitch");

        al.SetSourceProperty(
            _handle,
            SourceFloat.Pitch,
            pitch);

        _device.EndOperation("Set source pitch");
    }

    public void SetLooping(bool looping)
    {
        ThrowIfDisposed();
        using var operation = _device.EnterOperation();
        var al = _device.BeginOperation("Set source looping");

        al.SetSourceProperty(
            _handle,
            SourceBoolean.Looping,
            looping);

        _device.EndOperation("Set source looping");
    }

    private static void ValidateVector(
    Vector3 value,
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

    public void SetPosition(Vector3 position)
    {
        ThrowIfDisposed();

        ValidateVector(position, nameof(position));
        using var operation = _device.EnterOperation();
        var al = _device.BeginOperation("Set source position");

        al.SetSourceProperty(
            _handle,
            SourceVector3.Position,
            position.X,
            position.Y,
            position.Z);

        _device.EndOperation("Set source position");
    }

    public void SetVelocity(Vector3 velocity)
    {
        ThrowIfDisposed();

        ValidateVector(velocity, nameof(velocity));
        using var operation = _device.EnterOperation();
        var al = _device.BeginOperation("Set source velocity");

        al.SetSourceProperty(
            _handle,
            SourceVector3.Velocity,
            velocity.X,
            velocity.Y,
            velocity.Z);

        _device.EndOperation("Set source velocity");
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _device.EnsureOwnerThread();

        if (_handle != 0 && !_device.IsDisposed)
        {
            using var operation =
                _device.BeginOperation("Delete source");

            operation.Api.DeleteSource(_handle);

            operation.CheckError();
        }

        var buffer = _buffer;

        _buffer = null;
        _handle = 0;
        _disposed = true;

        buffer?.ReleaseReference();

        _device.UnregisterSource(this);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _device.ThrowIfDisposed();
        _device.EnsureOwnerThread();
    }
}