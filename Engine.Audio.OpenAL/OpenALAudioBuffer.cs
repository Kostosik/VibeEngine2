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

        var format = ConvertFormat(data.Format);

        unsafe
        {
            var al = _device.BeginOperation("Create buffer");

            _handle = al.GenBuffer();

            _device.EndOperation("Create buffer");

            if (_handle == 0)
            {
                throw new InvalidOperationException(
                    "Failed to create OpenAL audio buffer.");
            }

            try
            {
                var samples = data.Samples.Span;

                fixed (byte* dataPtr = samples)
                {
                    var bufferAl = _device.BeginOperation("Upload buffer data");

                    bufferAl.BufferData(
                        _handle,
                        format,
                        dataPtr,
                        samples.Length,
                        data.SampleRate);

                    _device.EndOperation("Upload buffer data");
                }
            }
            catch (Exception initializationException)
            {
                try
                {
                    var deleteAl = _device.BeginOperation("Delete buffer");

                    deleteAl.DeleteBuffer(_handle);

                    _device.EndOperation("Delete buffer");
                }
                catch (Exception cleanupException)
                {
                    throw new AggregateException(
                        "Failed to initialize the OpenAL audio buffer " +
                        "and clean up its resources.",
                        initializationException,
                        cleanupException);
                }
                finally
                {
                    _handle = 0;
                }

                throw;
            }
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
                var deleteAl = _device.BeginOperation("Delete buffer");

                deleteAl.DeleteBuffer(_handle);

                _device.EndOperation("Delete buffer");

                var error = _device.AL.GetError();

                if ((int)error != 0)
                {
                    throw new InvalidOperationException(
                        $"Failed to delete OpenAL buffer: {error}.");
                }
            }
        }

        _handle = 0;
        _disposed = true;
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

        checked
        {
            _referenceCount++;
        }
    }

    internal void ReleaseReference()
    {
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
    }
}