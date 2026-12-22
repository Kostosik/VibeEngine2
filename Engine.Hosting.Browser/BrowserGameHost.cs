using Engine.Camera;
using Engine.Core.Application;
using Engine.Core.Math;
using Engine.Graphics;
using Engine.Graphics.WebGL;
using Engine.Input;
using Engine.Runtime;
using System.Runtime.ExceptionServices;
using System.Runtime.Versioning;

namespace Engine.Hosting.Browser;

public static class BrowserGameHost
{
    private static BrowserGameHostSession? _activeSession;
    private static bool _startupInProgress;

    internal static BrowserGameHostSession? ActiveSession =>
        _activeSession;

    public static BrowserGameHostSession Start(
        Func<EngineRuntime, IApplication> createApplication,
        BrowserGameHostOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(createApplication);

        options ??= new BrowserGameHostOptions();

        ValidateOptions(options);
        BeginStartup();

        EngineRuntime? runtime = null;
        HostedApplication? hostedApplication = null;
        GameLoop? gameLoop = null;

        try
        {
            runtime = new EngineRuntime(options.RuntimeOptions);

            var application = createApplication(runtime)
                ?? throw new InvalidOperationException(
                    "The application factory returned null.");

            hostedApplication = new HostedApplication(application);

            gameLoop = new GameLoop(
                hostedApplication,
                runtime.SimulationRate,
                runtime.GameLoopOptions);
            runtime.AttachGameLoopDiagnostics(gameLoop);
            var session = new BrowserGameHostSession(
                runtime,
                gameLoop,
                hostedApplication);

            gameLoop.Initialize();

            _activeSession = session;

            return session;
        }
        catch (Exception startupException)
        {
            ThrowStartupException(
                startupException,
                CleanupStartup(
                    gameLoop,
                    hostedApplication,
                    runtime,
                    graphicsDevice: null,
                    graphicsContext: null));

            throw;
        }
        finally
        {
            _startupInProgress = false;
        }
    }

    [SupportedOSPlatform("browser")]
    public static async Task<BrowserGameHostSession> StartAsync(
        Func<EngineRuntime, IApplication> createApplication,
        BrowserGraphicsOptions graphicsOptions,
        BrowserGameHostOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(createApplication);
        ArgumentNullException.ThrowIfNull(graphicsOptions);

        graphicsOptions.Validate();

        options ??= new BrowserGameHostOptions();

        ValidateOptions(options);
        options.Input.Validate();
        BeginStartup();

        WebGLGraphicsDeviceContext? graphicsContext = null;
        IGraphicsDevice? graphicsDevice = null;
        EngineRuntime? runtime = null;
        HostedApplication? hostedApplication = null;
        GameLoop? gameLoop = null;
        BrowserInputBackend? inputBackend = null;
        try
        {
            graphicsContext = await WebGLGraphicsDeviceContext.CreateAsync(
                graphicsOptions.CanvasElementId,
                graphicsOptions.WebGLModuleUrl,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            var canvasSize = graphicsContext.GetCanvasSize();
            graphicsContext.ObserveCanvasResize();
            var camera = new Camera2D(
                new Vector2(
                    canvasSize.LogicalWidth,
                    canvasSize.LogicalHeight));

            var deviceFactory = new WebGLGraphicsDeviceFactory();

            graphicsDevice = deviceFactory.CreateDevice(
                graphicsContext,
                new WebGLGraphicsDeviceOptions(
                    canvasSize.LogicalWidth,
                    canvasSize.LogicalHeight,
                    canvasSize.FramebufferWidth,
                    canvasSize.FramebufferHeight,
                    camera));

            inputBackend = await BrowserInputBackend.CreateAsync(
                graphicsOptions.CanvasElementId,
                options.Input.ModuleUrl,
                cancellationToken);

            var inputActions = new InputActionMap();

            var input = new ActionInput(
                inputBackend,
                inputActions);

            var services = new EngineRuntimeServices(
                graphicsDevice,
                input,
                camera,
                inputActions,
                pointerInput: inputBackend,
                textInput: inputBackend);

            runtime = new EngineRuntime(
                options.RuntimeOptions,
                services);

            var application = createApplication(runtime)
                ?? throw new InvalidOperationException(
                    "The application factory returned null.");

            hostedApplication = new HostedApplication(application);

            gameLoop = new GameLoop(
                hostedApplication,
                runtime.SimulationRate,
                runtime.GameLoopOptions);

            runtime.AttachGameLoopDiagnostics(gameLoop);

            var session = new BrowserGameHostSession(
                runtime,
                gameLoop,
                hostedApplication,
                graphicsDevice,
                graphicsContext,
                camera,
                inputBackend);

            gameLoop.Initialize();

            _activeSession = session;

            return session;
        }
        catch (Exception startupException)
        {
            ThrowStartupException(
                startupException,
            CleanupStartup(
                gameLoop,
                hostedApplication,
                runtime,
                graphicsDevice,
                graphicsContext,
                inputBackend));

            throw;
        }
        finally
        {
            _startupInProgress = false;
        }
    }

    public static BrowserGameHostSession Start<TGame>(
        Func<EngineRuntime, TGame> createGame,
        BrowserGameHostOptions? options = null)
        where TGame : EngineGame
    {
        ArgumentNullException.ThrowIfNull(createGame);

        return Start(
            runtime => (IApplication)createGame(runtime),
            options);
    }

    [SupportedOSPlatform("browser")]
    public static Task<BrowserGameHostSession> StartAsync<TGame>(
        Func<EngineRuntime, TGame> createGame,
        BrowserGraphicsOptions graphicsOptions,
        BrowserGameHostOptions? options = null,
        CancellationToken cancellationToken = default)
        where TGame : EngineGame
    {
        ArgumentNullException.ThrowIfNull(createGame);

        return StartAsync(
            runtime => (IApplication)createGame(runtime),
            graphicsOptions,
            options,
            cancellationToken);
    }

    public static bool Frame(double deltaSeconds)
    {
        var session = _activeSession;

        return session is not null &&
               session.Frame(deltaSeconds);
    }

    public static void Shutdown()
    {
        _activeSession?.Shutdown();
    }

    internal static void ReleaseSession(
        BrowserGameHostSession session)
    {
        if (ReferenceEquals(_activeSession, session))
        {
            _activeSession = null;
        }
    }

    private static void ValidateOptions(
        BrowserGameHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options.RuntimeOptions);

        if (options.RuntimeOptions.ToolingEnabled)
        {
            throw new ArgumentException(
                "Browser Host currently requires tooling to be disabled.",
                nameof(options));
        }
    }

    private static void BeginStartup()
    {
        if (_activeSession is not null || _startupInProgress)
        {
            throw new InvalidOperationException(
                "A browser game session is already active or starting.");
        }

        _startupInProgress = true;
    }

    private static List<Exception> CleanupStartup(
        GameLoop? gameLoop,
        HostedApplication? hostedApplication,
        EngineRuntime? runtime,
        IGraphicsDevice? graphicsDevice,
        IDisposable? graphicsContext, IDisposable? inputBackend = null)
    {
        var errors = new List<Exception>();

        TryCleanup(() =>
        {
            if (gameLoop is not null &&
                gameLoop.IsInitialized &&
                !gameLoop.IsShutdown)
            {
                gameLoop.Shutdown();
            }
        }, errors);

        if (hostedApplication is not null)
        {
            TryCleanup(
                hostedApplication.Dispose,
                errors);
        }

        if (runtime is not null)
        {
            TryCleanup(
                runtime.Dispose,
                errors);
        }
        if (inputBackend is not null)
        {
            TryCleanup(
                inputBackend.Dispose,
                errors);
        }
        if (graphicsDevice is not null)
        {
            TryCleanup(
                graphicsDevice.Dispose,
                errors);
        }

        if (graphicsContext is not null)
        {
            TryCleanup(
                graphicsContext.Dispose,
                errors);
        }

        return errors;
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

    private static void ThrowStartupException(
        Exception startupException,
        List<Exception> cleanupErrors)
    {
        if (cleanupErrors.Count > 0)
        {
            cleanupErrors.Insert(0, startupException);

            throw new AggregateException(
                "Browser Host startup and cleanup failed.",
                cleanupErrors);
        }

        ExceptionDispatchInfo
            .Capture(startupException)
            .Throw();
    }

    private sealed class HostedApplication :
        IApplication,
        IDisposable
    {
        private readonly IApplication _inner;
        private bool _disposed;

        public HostedApplication(IApplication inner)
        {
            _inner = inner;
        }

        public void Initialize() =>
            _inner.Initialize();

        public void Update(Engine.Core.Time.TimeSnapshot time) =>
            _inner.Update(time);

        public void FixedUpdate(Engine.Core.Time.SimulationTime time) =>
            _inner.FixedUpdate(time);

        public void Render(double interpolationAlpha) =>
            _inner.Render(interpolationAlpha);

        public void Shutdown() =>
            _inner.Shutdown();

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_inner is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }
}