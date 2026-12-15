using Engine.Core.Application;
using Engine.Core.Time;
using Engine.Hosting.Server;
using Engine.Runtime;

namespace Engine.Tests.Runtime;

public sealed class DedicatedServerHostTests
{
    [Fact]
    public async Task RunAsync_ExecutesHeadlessGame_AndStopsOnCancellation()
    {
        using var cancellation = new CancellationTokenSource();

        ServerProbeGame? game = null;

        await DedicatedServerHost.RunAsync(
            runtime =>
            {
                game = new ServerProbeGame(
                    runtime,
                    cancellation);

                return game;
            },
            new DedicatedServerHostOptions
            {
                UpdateInterval = TimeSpan.FromMilliseconds(1)
            },
            cancellation.Token);

        Assert.NotNull(game);
        Assert.Equal(2, game.UpdateCount);
        Assert.Equal(1, game.ShutdownCount);
        Assert.Equal(0, game.RenderCount);
        Assert.False(game.HasClientServices);
    }

    [Fact]
    public async Task RunAsync_WhenInitializeAndShutdownFail_PreservesBothErrors()
    {
        var initializeException =
            new InvalidOperationException("Initialize failed.");

        var shutdownException =
            new InvalidOperationException("Shutdown failed.");

        var application = new FaultingApplication(
            new InvalidOperationException("Update should not run."),
            shutdownException,
            initializeException);

        var exception = await Assert.ThrowsAsync<AggregateException>(
            () => DedicatedServerHost.RunAsync(
                _ => application));

        var errors = exception.Flatten().InnerExceptions;

        Assert.Contains(
            errors,
            e => ReferenceEquals(e, initializeException));

        Assert.Contains(
            errors,
            e => ReferenceEquals(e, shutdownException));

        Assert.Equal(1, application.ShutdownCount);
        Assert.Equal(1, application.DisposeCount);
    }

    [Fact]
    public async Task RunAsync_WhenUpdateAndShutdownFail_PreservesBothErrors()
    {
        var updateException =
            new InvalidOperationException("Update failed.");

        var shutdownException =
            new InvalidOperationException("Shutdown failed.");

        var application = new FaultingApplication(
            updateException,
            shutdownException);

        var exception = await Assert.ThrowsAsync<AggregateException>(
            () => DedicatedServerHost.RunAsync(
                _ => application,
                new DedicatedServerHostOptions
                {
                    UpdateInterval = TimeSpan.FromMilliseconds(1)
                }));

        Assert.Contains(
            exception.InnerExceptions,
            e => ReferenceEquals(e, updateException));

        Assert.Contains(
            exception.InnerExceptions,
            e => ReferenceEquals(e, shutdownException));

        Assert.Equal(1, application.ShutdownCount);
        Assert.Equal(1, application.DisposeCount);
    }

    private sealed class FaultingApplication :
    IApplication,
    IDisposable
    {
        private readonly Exception _updateException;
        private readonly Exception _shutdownException;
        private readonly Exception? _initializeException;
        public int ShutdownCount { get; private set; }

        public int DisposeCount { get; private set; }

        public FaultingApplication(
            Exception updateException,
            Exception shutdownException,
            Exception? initializeException = null)
        {
            _updateException = updateException;
            _shutdownException = shutdownException;
            _initializeException = initializeException;
        }

        public void Initialize()
        {
            if (_initializeException is not null)
            {
                throw _initializeException;
            }
        }

        public void Update(TimeSnapshot time)
        {
            throw _updateException;
        }

        public void FixedUpdate(SimulationTime time)
        {
        }

        public void Render(double interpolationAlpha)
        {
        }

        public void Shutdown()
        {
            ShutdownCount++;
            throw _shutdownException;
        }

        public void Dispose()
        {
            DisposeCount++;
        }
    }

    private sealed class ServerProbeGame : EngineGame
    {
        private readonly CancellationTokenSource _cancellation;

        public int UpdateCount { get; private set; }

        public int ShutdownCount { get; private set; }

        public int RenderCount { get; private set; }

        public bool HasClientServices { get; private set; }

        public ServerProbeGame(
            EngineRuntime runtime,
            CancellationTokenSource cancellation)
            : base(runtime)
        {
            _cancellation = cancellation;
        }

        protected override void OnInitialize()
        {
            HasClientServices =
                Runtime.Services.HasRenderingServices ||
                Runtime.Services.HasInput ||
                Runtime.Services.HasAudio;
        }

        protected override void OnUpdate(TimeSnapshot time)
        {
            UpdateCount++;

            if (UpdateCount == 2)
            {
                _cancellation.Cancel();
            }
        }

        protected override void OnRender(double interpolationAlpha)
        {
            RenderCount++;
        }

        protected override void OnShutdown()
        {
            ShutdownCount++;
        }
    }
}