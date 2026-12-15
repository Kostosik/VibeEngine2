using Engine.Core.Application;
using Engine.Runtime;
using System.Runtime.ExceptionServices;

namespace Engine.Hosting.Browser;

public static class BrowserGameHost
{
    private static BrowserGameHostSession? _activeSession;

    internal static BrowserGameHostSession? ActiveSession =>
        _activeSession;

    public static BrowserGameHostSession Start(
        Func<EngineRuntime, IApplication> createApplication,
        BrowserGameHostOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(createApplication);

        options ??= new BrowserGameHostOptions();

        ArgumentNullException.ThrowIfNull(options.RuntimeOptions);

        if (options.RuntimeOptions.ToolingEnabled)
        {
            throw new ArgumentException(
                "Browser Host currently requires tooling to be disabled.",
                nameof(options));
        }

        if (_activeSession is not null)
        {
            throw new InvalidOperationException(
                "A browser game session is already active.");
        }

        EngineRuntime? runtime = null;
        HostedApplication? hostedApplication = null;

        try
        {
            runtime = new EngineRuntime(options.RuntimeOptions);

            var application = createApplication(runtime)
                ?? throw new InvalidOperationException(
                    "The application factory returned null.");

            hostedApplication = new HostedApplication(application);

            var gameLoop = new GameLoop(
                hostedApplication,
                runtime.SimulationRate);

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
            var cleanupErrors = new List<Exception>();

            try
            {
                hostedApplication?.Dispose();
            }
            catch (Exception exception)
            {
                cleanupErrors.Add(exception);
            }

            try
            {
                runtime?.Dispose();
            }
            catch (Exception exception)
            {
                cleanupErrors.Add(exception);
            }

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

            throw;
        }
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

    public static BrowserGameHostSession Start<TGame>(
        Func<EngineRuntime, TGame> createGame,
        BrowserGameHostOptions? options = null)
        where TGame : EngineGame
    {
        ArgumentNullException.ThrowIfNull(createGame);

        Func<EngineRuntime, IApplication> factory = runtime =>
            createGame(runtime);

        return Start(factory, options);
    }

    internal static void ReleaseSession(
        BrowserGameHostSession session)
    {
        if (ReferenceEquals(_activeSession, session))
        {
            _activeSession = null;
        }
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