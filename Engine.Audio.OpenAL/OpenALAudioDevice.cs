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
    private readonly HashSet<OpenALAudioSource> _sources = [];
    private readonly HashSet<OpenALAudioBuffer> _buffers = [];
    private readonly HashSet<OpenALAudioListener> _listeners = [];
    private bool _disposed;
    private static readonly object ContextLock = new();
    public IAudioBuffer CreateBuffer(AudioData data)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(data);

        return new OpenALAudioBuffer(this, data);
    }

    public bool IsDisposed => _disposed;

    public OpenALAudioDevice()
    {
        lock (ContextLock)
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
    }

    internal readonly ref struct OperationScope
    {
        private readonly OpenALAudioDevice _device;
        private readonly string _operation;

        public AL Api => _device._al;

        internal OperationScope(
            OpenALAudioDevice device,
            string operation)
        {
            _device = device;
            _operation = operation;

            Monitor.Enter(ContextLock);

            try
            {
                device.EnsureContextCurrent();

                var previousError = device._al.GetError();

                if ((int)previousError != 0)
                {
                    throw new InvalidOperationException(
                        $"Pending OpenAL error before '{operation}': " +
                        $"{previousError}.");
                }
            }
            catch
            {
                Monitor.Exit(ContextLock);
                throw;
            }
        }

        public void CheckError()
        {
            var error = _device._al.GetError();

            if ((int)error != 0)
            {
                throw new InvalidOperationException(
                    $"OpenAL operation '{_operation}' failed: {error}.");
            }
        }

        public void Dispose()
        {
            Monitor.Exit(ContextLock);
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

    private static void DisposeResources<T>(
    HashSet<T> resources,
    List<Exception> errors)
    where T : IDisposable
    {
        foreach (var resource in resources.ToArray())
        {
            try
            {
                resource.Dispose();
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }
    }
    public void ReleaseSources()
    {
        ThrowIfDisposed();
        EnsureOwnerThread();

        var errors = new List<Exception>();

        DisposeResources(_sources, errors);

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "One or more OpenAL sources failed to dispose.",
                errors);
        }
    }
    public void Dispose()
    {
        lock (ContextLock)
        {
            if (_disposed)
            {
                return;
            }

            EnsureOwnerThread();

            var errors = new List<Exception>();

            DisposeResources(_sources, errors);
            DisposeResources(_listeners, errors);
            DisposeResources(_buffers, errors);

            _disposed = true;

            unsafe
            {
                if (_context != null)
                {
                    try
                    {
                        if (_alc.GetCurrentContext() == _context)
                        {
                            if (!_alc.MakeContextCurrent(null))
                            {
                                throw new InvalidOperationException(
                                    "Failed to deactivate the OpenAL context.");
                            }
                        }

                        _alc.DestroyContext(_context);

                        _context = null;
                    }
                    catch (Exception exception)
                    {
                        errors.Add(exception);
                    }
                }

                if (_device != null)
                {
                    try
                    {
                        if (!_alc.CloseDevice(_device))
                        {
                            throw new InvalidOperationException(
                                "Failed to close the OpenAL audio device.");
                        }

                        _device = null;
                    }
                    catch (Exception exception)
                    {
                        errors.Add(exception);
                    }
                }
            }

            _sources.Clear();
            _listeners.Clear();
            _buffers.Clear();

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
    }
    internal void RegisterSource(OpenALAudioSource source)
    {
        ThrowIfDisposed();
        EnsureOwnerThread();

        _sources.Add(source);
    }

    internal void UnregisterSource(OpenALAudioSource source)
    {
        EnsureOwnerThread();

        _sources.Remove(source);
    }

    internal void RegisterBuffer(OpenALAudioBuffer buffer)
    {
        ThrowIfDisposed();
        EnsureOwnerThread();

        _buffers.Add(buffer);
    }

    internal void UnregisterBuffer(OpenALAudioBuffer buffer)
    {
        EnsureOwnerThread();

        _buffers.Remove(buffer);
    }

    internal void RegisterListener(OpenALAudioListener listener)
    {
        ThrowIfDisposed();
        EnsureOwnerThread();

        _listeners.Add(listener);
    }

    internal void UnregisterListener(OpenALAudioListener listener)
    {
        EnsureOwnerThread();

        _listeners.Remove(listener);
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

    internal OperationScope BeginOperation(string operation)
    {
        return new OperationScope(this, operation);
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