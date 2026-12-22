using Engine.Core.Math;

namespace Engine.Audio.Null;

internal sealed class NullAudioSource : IAudioSource
{
    private readonly NullAudioDevice _device;
    private readonly NullAudioBuffer _buffer;
    private readonly TimeProvider _timeProvider;

    private AudioPlaybackState _state =
        AudioPlaybackState.Ready;

    private long _lastTimestamp;
    private double _positionSeconds;

    private float _pitch = 1f;
    private bool _looping;
    private bool _disposed;

    internal NullAudioSource(
        NullAudioDevice device,
        NullAudioBuffer buffer,
        TimeProvider timeProvider)
    {
        _device = device;
        _buffer = buffer;
        _timeProvider = timeProvider;
    }

    public AudioPlaybackState State
    {
        get
        {
            EnsureOperational();

            UpdatePlayback();

            return _state;
        }
    }

    public void Play()
    {
        EnsureOperational();

        UpdatePlayback();

        if (_state != AudioPlaybackState.Paused)
        {
            _positionSeconds = 0;
        }

        _lastTimestamp = _timeProvider.GetTimestamp();

        _state = AudioPlaybackState.Playing;
    }

    public void Pause()
    {
        EnsureOperational();

        UpdatePlayback();

        if (_state == AudioPlaybackState.Playing)
        {
            _state = AudioPlaybackState.Paused;
        }
    }

    public void Stop()
    {
        EnsureOperational();

        _positionSeconds = 0;

        _state = AudioPlaybackState.Stopped;
    }

    public void Rewind()
    {
        EnsureOperational();

        _positionSeconds = 0;

        _state = AudioPlaybackState.Ready;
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

    public void SetPitch(float pitch)
    {
        EnsureOperational();

        if (!float.IsFinite(pitch) || pitch <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pitch));
        }

        UpdatePlayback();

        _pitch = pitch;
    }

    public void SetLooping(bool looping)
    {
        EnsureOperational();

        UpdatePlayback();

        _looping = looping;
    }

    public void SetPosition(Vector3 position)
    {
        EnsureOperational();
    }

    public void SetVelocity(Vector3 velocity)
    {
        EnsureOperational();
    }

    private void UpdatePlayback()
    {
        if (_state != AudioPlaybackState.Playing)
        {
            return;
        }

        var timestamp = _timeProvider.GetTimestamp();

        var elapsed = _timeProvider.GetElapsedTime(
            _lastTimestamp,
            timestamp);

        _lastTimestamp = timestamp;

        _positionSeconds +=
            elapsed.TotalSeconds * _pitch;

        var duration = _buffer.DurationSeconds;

        if (_positionSeconds < duration)
        {
            return;
        }

        if (_looping)
        {
            _positionSeconds %= duration;

            return;
        }

        _positionSeconds = duration;

        _state = AudioPlaybackState.Completed;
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

        _buffer.ReleaseReference();

        _device.UnregisterSource(this);

        _disposed = true;
    }
}