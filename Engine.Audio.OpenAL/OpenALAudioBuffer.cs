using Engine.Audio.Data;
using Silk.NET.OpenAL;

namespace Engine.Audio.OpenAL;

public sealed class OpenALAudioBuffer : IAudioBuffer
{
    private readonly OpenALAudioDevice _device;

    private uint _handle;
    private bool _disposed;
    private int _referenceCount;
    public uint Handle
    {
        get
        {
            ThrowIfDisposed();
            _device.ThrowIfDisposed();

            return _handle;
        }
    }

    public OpenALAudioBuffer(
    OpenALAudioDevice device,
    AudioData data)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(data);

        _device = device;
        _device.ThrowIfDisposed();
        _device.EnsureOwnerThread();

        var format = ConvertFormat(data.Format);

        _device.RegisterBuffer(this);

        try
        {
            using (var operation =
                _device.BeginOperation("Create buffer"))
            {
                _handle = operation.Api.GenBuffer();

                operation.CheckError();
            }

            if (_handle == 0)
            {
                throw new InvalidOperationException(
                    "Failed to create OpenAL audio buffer.");
            }

            unsafe
            {
                var samples = data.Samples.Span;

                fixed (byte* dataPtr = samples)
                {
                    using var operation =
                        _device.BeginOperation("Upload buffer data");

                    operation.Api.BufferData(
                        _handle,
                        format,
                        dataPtr,
                        samples.Length,
                        data.SampleRate);

                    operation.CheckError();
                }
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
                    "Failed to initialize and dispose OpenAL buffer.",
                    initializationException,
                    cleanupException);
            }

            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _device.EnsureOwnerThread();

        if (!_device.IsDisposed)
        {
            if (_referenceCount > 0)
            {
                throw new InvalidOperationException(
                    "Cannot dispose an audio buffer " +
                    "while it is referenced by audio sources.");
            }

            if (_handle != 0)
            {
                using var operation =
                    _device.BeginOperation("Delete buffer");

                operation.Api.DeleteBuffer(_handle);

                operation.CheckError();
            }
        }

        _handle = 0;
        _disposed = true;

        _device.UnregisterBuffer(this);
    }

    private static BufferFormat ConvertFormat(AudioFormat format)
    {
        return format switch
        {
            AudioFormat.Mono8 => BufferFormat.Mono8,
            AudioFormat.Stereo8 => BufferFormat.Stereo8,
            AudioFormat.Mono16 => BufferFormat.Mono16,
            AudioFormat.Stereo16 => BufferFormat.Stereo16,

            _ => throw new ArgumentOutOfRangeException(
                nameof(format),
                format,
                "Unsupported audio format.")
        };
    }
    internal void AcquireReference()
    {
        ThrowIfDisposed();

        _device.ThrowIfDisposed();
        _device.EnsureOwnerThread();

        checked
        {
            _referenceCount++;
        }
    }

    internal void ReleaseReference()
    {
        _device.EnsureOwnerThread();

        if (_referenceCount <= 0)
        {
            throw new InvalidOperationException(
                "Audio buffer has no active references.");
        }

        _referenceCount--;
    }
    internal bool BelongsTo(
    OpenALAudioDevice device)
    {
        return ReferenceEquals(
            _device,
            device);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _device.ThrowIfDisposed();
        _device.EnsureOwnerThread();
    }
}