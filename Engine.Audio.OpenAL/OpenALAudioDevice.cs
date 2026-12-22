using Engine.Audio.Data;
using Silk.NET.OpenAL;

namespace Engine.Audio.OpenAL;

public sealed class OpenALAudioDevice : IAudioDevice
{
    private readonly AL _al;
    private readonly ALContext _alc;
    private readonly int _ownerThreadId =
    Environment.CurrentManagedThreadId;
    private unsafe Device* _device;
    private unsafe Context* _context;

    private bool _disposed;

    public IAudioBuffer CreateBuffer(AudioData data)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(data);

        return new OpenALAudioBuffer(this, data);
    }

    internal AL AL
    {
        get
        {
            EnsureContextCurrent();

            return _al;
        }
    }

    public bool IsDisposed => _disposed;

    public OpenALAudioDevice()
    {
        _al = AL.GetApi(
            soft: true);

        _alc = ALContext.GetApi(
            soft: true);

        try
        {
            unsafe
            {
                _device = _alc.OpenDevice(null);

                if (_device == null)
                {
                    throw new InvalidOperationException(
                        "Failed to open the default OpenAL audio device.");
                }

                _context = _alc.CreateContext(_device, null);

                if (_context == null)
                {
                    throw new InvalidOperationException(
                        "Failed to create the OpenAL audio context.");
                }

                if (!_alc.MakeContextCurrent(_context))
                {
                    throw new InvalidOperationException(
                        "Failed to make the OpenAL audio context current.");
                }
            }
        }
        catch
        {
            try
            {
                Dispose();
            }
            catch
            {
                // Сохраняем первоначальную ошибку инициализации.
            }

            throw;
        }
    }

    public IAudioSource CreateSource(
        IAudioBuffer buffer)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(buffer);

        return new OpenALAudioSource(
            this,
            buffer);
    }

    public IAudioListener CreateListener()
    {
        ThrowIfDisposed();

        return new OpenALAudioListener(
            this);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        EnsureOwnerThread();
        _disposed = true;

        var errors = new List<Exception>();

        unsafe
        {
            try
            {
                if (_context != null &&
                    _alc.GetCurrentContext() == _context)
                {
                    if (!_alc.MakeContextCurrent(null))
                    {
                        throw new InvalidOperationException(
                            "Failed to deactivate the OpenAL context.");
                    }
                }
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }

            if (_context != null)
            {
                var context = _context;
                _context = null;

                try
                {
                    _alc.DestroyContext(context);
                }
                catch (Exception exception)
                {
                    errors.Add(exception);
                }
            }

            if (_device != null)
            {
                var device = _device;
                _device = null;

                try
                {
                    _alc.CloseDevice(device);
                }
                catch (Exception exception)
                {
                    errors.Add(exception);
                }
            }
        }

        try
        {
            _alc.Dispose();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        try
        {
            _al.Dispose();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "One or more OpenAL resources failed to dispose.",
                errors);
        }
    }

    internal unsafe void EnsureContextCurrent()
    {
        ThrowIfDisposed();
        EnsureOwnerThread();

        if (_context == null)
        {
            throw new InvalidOperationException(
                "OpenAL context is not initialized.");
        }

        if (_alc.GetCurrentContext() == _context)
        {
            return;
        }

        if (!_alc.MakeContextCurrent(_context))
        {
            throw new InvalidOperationException(
                "Failed to activate the OpenAL context.");
        }
    }

    internal AL BeginOperation(string operation)
    {
        EnsureContextCurrent();

        var previousError = _al.GetError();

        if ((int)previousError != 0)
        {
            throw new InvalidOperationException(
                $"Pending OpenAL error before '{operation}': " +
                $"{previousError}.");
        }

        return _al;
    }

    internal void EndOperation(string operation)
    {
        var error = _al.GetError();

        if ((int)error != 0)
        {
            throw new InvalidOperationException(
                $"OpenAL operation '{operation}' failed: {error}.");
        }
    }

    internal void EnsureOwnerThread()
    {
        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            throw new InvalidOperationException(
                "OpenAL operations must be performed " +
                "on the device owner thread.");
        }
    }
    internal void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}