using Engine.Core.Application;
using Engine.Runtime;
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

        cancellationToken.ThrowIfCancellationRequested();

        var runtime = new EngineRuntime(
            options.RuntimeOptions,
            new EngineRuntimeServices());

        HostedApplication? hostedApplication = null;
        GameLoop? gameLoop = null;
        Exception? failure = null;

        try
        {
            var application = createApplication(runtime)
                ?? throw new InvalidOperationException(
                    "The application factory returned null.");

            hostedApplication = new HostedApplication(application);

            gameLoop = new GameLoop(
                hostedApplication,
                runtime.SimulationRate);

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

            _inner.Shutdown();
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