using Engine.Content;
using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Application;
using Engine.Core.Assets;
using Engine.Core.Time;
using Engine.Runtime;
using Engine.Serialization.Content;
using System.Runtime.ExceptionServices;

namespace Engine.Hosting.Server;

public static class DedicatedServerHost
{
    public static async Task RunAsync(
        Func<EngineRuntime, IApplication> createApplication,
        DedicatedServerHostOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(createApplication);

        options ??= new DedicatedServerHostOptions();

        ArgumentNullException.ThrowIfNull(options.RuntimeOptions);

        if (options.RuntimeOptions.ToolingEnabled)
        {
            throw new ArgumentException(
                "Dedicated server requires ToolingEnabled = false.",
                nameof(options));
        }

        if (options.UpdateInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options.UpdateInterval));
        }

        if (options.MaximumFrameDelta <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options.MaximumFrameDelta));
        }

        if (options.MaximumFixedStepsPerUpdate <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options.MaximumFixedStepsPerUpdate));
        }

        cancellationToken.ThrowIfCancellationRequested();

        var assetsDirectory = Path.GetFullPath(
    options.AssetsDirectory
    ?? Path.Combine(
        AppContext.BaseDirectory,
        "Assets"));

        Directory.CreateDirectory(assetsDirectory);

        var assetSource = new FileAssetSource(assetsDirectory);
        var contentCatalog = new FileContentCatalog(assetsDirectory);
        var contentLoaders = new ContentLoaderRegistry();

        // Загрузчики данных, которым не требуется графическое устройство.
        contentLoaders.RegisterBuiltInLoaders();

        options.ConfigureContentLoaders?.Invoke(
            contentLoaders);

        // Регистрация загрузчиков конкретной игры.
        options.ConfigureContentLoaders?.Invoke(contentLoaders);

        var content = new ContentManager(
            assetSource,
            contentCatalog,
            contentLoaders);

        HostedApplication? hostedApplication = null;
        GameLoop? gameLoop = null;
        Exception? failure = null;
        EngineRuntime? runtime = null;
        try
        {
            runtime = new EngineRuntime(
                options.RuntimeOptions,
                new EngineRuntimeServices(content));

            var application = createApplication(runtime)
                ?? throw new InvalidOperationException(
                    "The application factory returned null.");

            hostedApplication = new HostedApplication(application);

            gameLoop = new GameLoop(
                hostedApplication,
                runtime.SimulationRate,
                new StopwatchClock(),
                new Duration(options.MaximumFrameDelta),
                options.MaximumFixedStepsPerUpdate);

            gameLoop.Initialize();

            using var timer = new PeriodicTimer(
                options.UpdateInterval);

            while (await timer.WaitForNextTickAsync(
                cancellationToken).ConfigureAwait(false))
            {
                gameLoop.Update();
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // Нормальное завершение сервера.
        }
        catch (Exception exception)
        {
            failure = exception;

            // GameLoop.Initialize() подавляет исключение из Shutdown().
            // Забираем его из HostedApplication, чтобы не потерять.
            if (hostedApplication?.ShutdownException is { } shutdownException)
            {
                AddFailure(
                    ref failure,
                    shutdownException,
                    "Server application initialization and shutdown both failed.");
            }
        }
        finally
        {
            if (gameLoop is { IsInitialized: true, IsShutdown: false })
            {
                try
                {
                    gameLoop.Shutdown();
                }
                catch (Exception exception)
                {
                    AddFailure(
                        ref failure,
                        exception,
                        "Server update and shutdown both failed.");
                }
            }

            if (hostedApplication is not null)
            {
                try
                {
                    hostedApplication.Dispose();
                }
                catch (Exception exception)
                {
                    AddFailure(
                        ref failure,
                        exception,
                        "Server application cleanup failed.");
                }
            }

            if (runtime is not null)
            {
                try
                {
                    runtime.Dispose();
                }
                catch (Exception exception)
                {
                    AddFailure(
                        ref failure,
                        exception,
                        "Server runtime cleanup failed.");
                }
            }

            try
            {
                content.Dispose();
            }
            catch (Exception exception)
            {
                AddFailure(
                    ref failure,
                    exception,
                    "Server content cleanup failed.");
            }
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo
                .Capture(failure)
                .Throw();
        }
    }

    private static void AddFailure(
    ref Exception? failure,
    Exception exception,
    string message)
    {
        failure = failure is null
            ? exception
            : new AggregateException(
                message,
                failure,
                exception);
    }

    private sealed class HostedApplication :
        IApplication,
        IDisposable
    {
        public Exception? ShutdownException { get; private set; }
        private readonly IApplication _inner;
        private bool _shutdown;
        private bool _disposed;

        public HostedApplication(IApplication inner)
        {
            ArgumentNullException.ThrowIfNull(inner);
            _inner = inner;
        }

        public void Initialize() =>
            _inner.Initialize();

        public void Update(
            Engine.Core.Time.TimeSnapshot time) =>
            _inner.Update(time);

        public void FixedUpdate(
            Engine.Core.Time.SimulationTime time) =>
            _inner.FixedUpdate(time);

        public void Render(double interpolationAlpha) =>
            _inner.Render(interpolationAlpha);

        public void Shutdown()
        {
            if (_shutdown)
            {
                return;
            }

            _shutdown = true;

            try
            {
                _inner.Shutdown();
            }
            catch (Exception exception)
            {
                ShutdownException = exception;
                throw;
            }
        }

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