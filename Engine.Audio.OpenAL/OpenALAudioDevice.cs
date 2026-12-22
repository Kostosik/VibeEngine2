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
    private bool _shutdownStarted;
    private static readonly object ContextLock = new();

    public AudioCapabilities Capabilities =>
    AudioCapabilities.AudioOutput |
    AudioCapabilities.SpatialAudio;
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
            (_al, _alc) = CreateApis();

            try
            {
                unsafe
                {
                    _device = _alc.OpenDevice(null);

                    if (_device == null)
                    {
                        throw new AudioDeviceUnavailableException(
                            "Failed to open the default OpenAL audio device.");
                    }

                    BeginContextOperation("Create context");

                    _context = _alc.CreateContext(_device, null);

                    EndContextOperation("Create context");

                    if (_context == null)
                    {
                        throw new InvalidOperationException(
                            "Failed to create the OpenAL audio context.");
                    }

                    EnsureContextCurrent();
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
                        "Failed to initialize and dispose OpenAL device.",
                        initializationException,
                        cleanupException);
                }

                throw;
            }
        }
    }

    private static (AL Al, ALContext Alc) CreateApis()
    {
        var al = AL.GetApi(soft: true);

        try
        {
            var alc = ALContext.GetApi(soft: true);

            return (al, alc);
        }
        catch (Exception initializationException)
        {
            try
            {
                al.Dispose();
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    "Failed to initialize OpenAL API bindings.",
                    initializationException,
                    cleanupException);
            }

            throw;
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

            _shutdownStarted = true;

            var errors = new List<Exception>();

            DisposeResources(_sources, errors);
            DisposeResources(_listeners, errors);
            DisposeResources(_buffers, errors);

            if (errors.Count > 0)
            {
                throw new AggregateException(
                    "Failed to release OpenAL resources.",
                    errors);
            }

            unsafe
            {
                if (_context != null)
                {
                    if (_alc.GetCurrentContext() == _context)
                    {
                        BeginContextOperation("Deactivate context");

                        var deactivated = _alc.MakeContextCurrent(null);

                        EndContextOperation("Deactivate context");

                        if (!deactivated)
                        {
                            throw new InvalidOperationException(
                                "Failed to deactivate the OpenAL context.");
                        }
                    }

                    BeginContextOperation("Destroy context");

                    _alc.DestroyContext(_context);

                    EndContextOperation("Destroy context");

                    _context = null;
                }

                if (_device != null)
                {
                    if (!_alc.CloseDevice(_device))
                    {
                        throw new InvalidOperationException(
                            "Failed to close the OpenAL audio device.");
                    }

                    _device = null;
                }
            }

            _disposed = true;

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
                    "Failed to dispose OpenAL API bindings.",
                    errors);
            }
        }
    }

    private unsafe void BeginContextOperation(string operation)
    {
        var error = _alc.GetError(_device);

        if ((int)error != 0)
        {
            throw new InvalidOperationException(
                $"Pending OpenAL context error before " +
                $"'{operation}': {error}.");
        }
    }

    private unsafe void EndContextOperation(string operation)
    {
        var error = _alc.GetError(_device);

        if ((int)error != 0)
        {
            throw new InvalidOperationException(
                $"OpenAL context operation " +
                $"'{operation}' failed: {error}.");
        }
    }

    internal void RegisterSource(OpenALAudioSource source)
    {
        EnsureResourceCreationAllowed();

        _sources.Add(source);
    }

    internal void UnregisterSource(OpenALAudioSource source)
    {
        EnsureOwnerThread();

        _sources.Remove(source);
    }

    internal void RegisterBuffer(OpenALAudioBuffer buffer)
    {
        EnsureResourceCreationAllowed();

        _buffers.Add(buffer);
    }

    internal void UnregisterBuffer(OpenALAudioBuffer buffer)
    {
        EnsureOwnerThread();

        _buffers.Remove(buffer);
    }

    internal void RegisterListener(OpenALAudioListener listener)
    {
        EnsureResourceCreationAllowed();

        _listeners.Add(listener);
    }

    internal void UnregisterListener(OpenALAudioListener listener)
    {
        EnsureOwnerThread();

        _listeners.Remove(listener);
    }
    private unsafe void EnsureContextCurrent()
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

        BeginContextOperation("Activate context");

        var activated = _alc.MakeContextCurrent(_context);

        EndContextOperation("Activate context");

        if (!activated)
        {
            throw new InvalidOperationException(
                "Failed to activate the OpenAL context.");
        }
    }

    public void ValidateExecutionContext()
    {
        EnsureOwnerThread();
    }

    internal OperationScope BeginOperation(string operation)
    {
        EnsureResourceCreationAllowed();

        return new OperationScope(this, operation);
    }
    internal OperationScope BeginCleanupOperation(string operation)
    {
        return new OperationScope(this, operation);
    }
    private void EnsureResourceCreationAllowed()
    {
        ThrowIfDisposed();
        EnsureOwnerThread();

        if (_shutdownStarted)
        {
            throw new InvalidOperationException(
                "OpenAL device shutdown has already started.");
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