using Engine.Core.Application;
using Engine.Core.Time;
using Engine.Graphics;
using Engine.Runtime;
using System.Runtime.ExceptionServices;

namespace Engine.Hosting.Browser;

public sealed class BrowserGameHostSession : IDisposable
{
    private readonly EngineRuntime _runtime;
    private readonly GameLoop _gameLoop;
    private readonly IDisposable _applicationLifetime;

    private readonly IGraphicsDevice? _graphicsDevice;
    private readonly IDisposable? _graphicsContext;

    private bool _shutdown;

    internal BrowserGameHostSession(
        EngineRuntime runtime,
        GameLoop gameLoop,
        IDisposable applicationLifetime,
        IGraphicsDevice? graphicsDevice = null,
        IDisposable? graphicsContext = null)
    {
        _runtime = runtime;
        _gameLoop = gameLoop;
        _applicationLifetime = applicationLifetime;
        _graphicsDevice = graphicsDevice;
        _graphicsContext = graphicsContext;
    }

    public bool IsShutdown => _shutdown;

    public bool Frame(double deltaSeconds)
    {
        if (_shutdown)
        {
            return false;
        }

        try
        {
            if (!double.IsFinite(deltaSeconds) || deltaSeconds < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(deltaSeconds));
            }

            _gameLoop.Update(
                Duration.FromSeconds(deltaSeconds));

            if (_shutdown || _gameLoop.IsShutdown)
            {
                return false;
            }

            _gameLoop.Render();

            return !_shutdown;
        }
        catch
        {
            try
            {
                Shutdown();
            }
            catch
            {
                // Сохраняем исходную ошибку игрового кадра.
            }

            throw;
        }
    }

    public void Shutdown()
    {
        if (_shutdown)
        {
            return;
        }

        _shutdown = true;

        var errors = new List<Exception>();

        TryCleanup(() =>
        {
            if (_gameLoop.IsInitialized && !_gameLoop.IsShutdown)
            {
                _gameLoop.Shutdown();
            }
        }, errors);

        TryCleanup(
            _applicationLifetime.Dispose,
            errors);

        TryCleanup(
            _runtime.Dispose,
            errors);

        if (_graphicsDevice is not null)
        {
            TryCleanup(
                _graphicsDevice.Dispose,
                errors);
        }

        if (_graphicsContext is not null)
        {
            TryCleanup(
                _graphicsContext.Dispose,
                errors);
        }

        BrowserGameHost.ReleaseSession(this);

        if (errors.Count == 1)
        {
            ExceptionDispatchInfo
                .Capture(errors[0])
                .Throw();
        }

        if (errors.Count > 1)
        {
            throw new AggregateException(
                "Browser game session shutdown failed.",
                errors);
        }
    }

    private static void TryCleanup(
        Action cleanup,
        List<Exception> errors)
    {
        try
        {
            cleanup();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }
    }

    public void Dispose() =>
        Shutdown();
}