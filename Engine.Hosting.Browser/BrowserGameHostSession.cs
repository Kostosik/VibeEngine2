using Engine.Camera;
using Engine.Core.Application;
using Engine.Core.Time;
using Engine.Core.Math;
using Engine.Graphics.WebGL;
using Engine.Runtime;
using System.Runtime.ExceptionServices;

namespace Engine.Hosting.Browser;

public sealed class BrowserGameHostSession : IDisposable
{
    private readonly EngineRuntime _runtime;
    private readonly GameLoop _gameLoop;
    private readonly IDisposable _applicationLifetime;

    private readonly IGraphicsDevice? _graphicsDevice;
    private readonly WebGLGraphicsDeviceContext? _graphicsContext;
    private readonly Camera2D? _camera;
    private readonly IDisposable? _inputBackend;
    private bool _shutdown;

    internal BrowserGameHostSession(
        EngineRuntime runtime,
        GameLoop gameLoop,
        IDisposable applicationLifetime,
        IGraphicsDevice? graphicsDevice = null,
        WebGLGraphicsDeviceContext? graphicsContext = null,
        Camera2D? camera = null,
        IDisposable? inputBackend = null)
    {
        _runtime = runtime;
        _gameLoop = gameLoop;
        _applicationLifetime = applicationLifetime;

        _graphicsDevice = graphicsDevice;
        _graphicsContext = graphicsContext;
        _camera = camera;
        _inputBackend = inputBackend;
    }

    public bool IsShutdown => _shutdown;

    private void ApplyPendingCanvasResize()
    {
        if (_graphicsDevice is null ||
            _graphicsContext is null ||
            _camera is null)
        {
            return;
        }

        if (!_graphicsContext.TryTakePendingCanvasResize(
                out var size))
        {
            return;
        }

        _camera.SetViewportSize(
            new Vector2(
                size.LogicalWidth,
                size.LogicalHeight));

        _graphicsDevice.Resize(
            size.LogicalWidth,
            size.LogicalHeight,
            size.FramebufferWidth,
            size.FramebufferHeight);
    }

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
            ApplyPendingCanvasResize();
            _gameLoop.Update(
                Duration.FromSeconds(deltaSeconds));

            if (_shutdown || _gameLoop.IsShutdown)
            {
                return false;
            }

            if (_graphicsDevice is null)
            {
                _gameLoop.Render();
                return !_shutdown;
            }

            

            _graphicsDevice.BeginFrame();

            _gameLoop.Render();

            _graphicsDevice.EndFrame();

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

        if (_inputBackend is not null)
        {
            TryCleanup(
                _inputBackend.Dispose,
                errors);
        }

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