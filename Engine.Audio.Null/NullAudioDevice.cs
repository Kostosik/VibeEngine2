using Engine.Audio.Data;

namespace Engine.Audio.Null;

public sealed class NullAudioDevice : IAudioDevice
{
    private readonly int _ownerThreadId =
        Environment.CurrentManagedThreadId;

    private readonly TimeProvider _timeProvider;

    private readonly HashSet<NullAudioBuffer> _buffers = [];
    private readonly HashSet<NullAudioSource> _sources = [];
    private readonly HashSet<NullAudioListener> _listeners = [];

    private bool _disposed;
    private bool _shutdownStarted;

    public AudioCapabilities Capabilities =>
        AudioCapabilities.None;

    public NullAudioDevice(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public IAudioBuffer CreateBuffer(AudioData data)
    {
        EnsureOperational();

        ArgumentNullException.ThrowIfNull(data);

        var buffer = new NullAudioBuffer(this, data);

        _buffers.Add(buffer);

        return buffer;
    }

    public IAudioSource CreateSource(IAudioBuffer buffer)
    {
        EnsureOperational();

        ArgumentNullException.ThrowIfNull(buffer);

        if (buffer is not NullAudioBuffer nullBuffer ||
            !nullBuffer.BelongsTo(this))
        {
            throw new ArgumentException(
                "Audio buffer belongs to another device.",
                nameof(buffer));
        }

        nullBuffer.AcquireReference();

        try
        {
            var source = new NullAudioSource(
                this,
                nullBuffer,
                _timeProvider);

            _sources.Add(source);

            return source;
        }
        catch
        {
            nullBuffer.ReleaseReference();
            throw;
        }
    }

    public IAudioListener CreateListener()
    {
        EnsureOperational();

        var listener = new NullAudioListener(this);

        _listeners.Add(listener);

        return listener;
    }

    public void ReleaseSources()
    {
        ValidateExecutionContext();

        ObjectDisposedException.ThrowIf(_disposed, this);

        foreach (var source in _sources.ToArray())
        {
            source.Dispose();
        }
    }

    public void ValidateExecutionContext()
    {
        if (Environment.CurrentManagedThreadId !=
            _ownerThreadId)
        {
            throw new InvalidOperationException(
                "Null Audio operations must be performed " +
                "on the device owner thread.");
        }
    }

    internal void EnsureOperational()
    {
        ValidateExecutionContext();

        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_shutdownStarted)
        {
            throw new InvalidOperationException(
                "Audio device shutdown has already started.");
        }
    }

    internal void UnregisterBuffer(NullAudioBuffer buffer)
    {
        _buffers.Remove(buffer);
    }

    internal void UnregisterSource(NullAudioSource source)
    {
        _sources.Remove(source);
    }

    internal void UnregisterListener(NullAudioListener listener)
    {
        _listeners.Remove(listener);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        ValidateExecutionContext();

        _shutdownStarted = true;

        ReleaseSources();

        foreach (var listener in _listeners.ToArray())
        {
            listener.Dispose();
        }

        foreach (var buffer in _buffers.ToArray())
        {
            buffer.Dispose();
        }

        _disposed = true;
    }
}