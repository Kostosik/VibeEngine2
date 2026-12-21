using Engine.Content;
using Engine.Core.Application;
using Engine.Core.Assets;
using Engine.Core.Time;
using Engine.Hosting.Server;
using Engine.Runtime;
using Engine.Scripting;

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
    public async Task RunAsync_LoadsBuiltInContent_AndDisposesContentManager()
    {
        var assetsDirectory = Path.Combine(
            Path.GetTempPath(),
            Guid.NewGuid().ToString("N"));

        var scriptsDirectory = Path.Combine(
            assetsDirectory,
            "Scripts");

        Directory.CreateDirectory(scriptsDirectory);

        try
        {
            File.WriteAllText(
                Path.Combine(scriptsDirectory, "Server.script.json"),
                """
            {
              "formatVersion": 1,
              "scriptId": "server.test",
              "defaultConfiguration": {
                "speed": 3.5
              }
            }
            """);

            using var cancellation = new CancellationTokenSource();

            IContentManager? capturedContent = null;
            ScriptDefinition? loadedDefinition = null;
            var configureCallCount = 0;

            await DedicatedServerHost.RunAsync(
                runtime => new ServerContentProbeGame(
                    runtime,
                    cancellation,
                    (content, definition) =>
                    {
                        capturedContent = content;
                        loadedDefinition = definition;
                    }),
                new DedicatedServerHostOptions
                {
                    AssetsDirectory = assetsDirectory,
                    UpdateInterval = TimeSpan.FromMilliseconds(1),
                    ConfigureContentLoaders = _ =>
                        configureCallCount++
                },
                cancellation.Token);

            Assert.Equal(1, configureCallCount);

            Assert.NotNull(loadedDefinition);
            Assert.Equal("server.test", loadedDefinition.ScriptId);

            Assert.NotNull(capturedContent);

            Assert.Throws<ObjectDisposedException>(
                () => capturedContent.Load<ScriptDefinition>(
                    new AssetPath("Scripts/Server.script.json")));
        }
        finally
        {
            if (Directory.Exists(assetsDirectory))
            {
                Directory.Delete(assetsDirectory, recursive: true);
            }
        }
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
    public async Task RunAsync_WhenApplicationFactoryFails_DisposesRuntimeAndContent()
    {
        var assetsDirectory = Path.Combine(
            Path.GetTempPath(),
            "VibeEngine.ServerHost",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(assetsDirectory);

        EngineRuntime? capturedRuntime = null;
        IContentManager? capturedContent = null;

        var factoryException = new InvalidOperationException(
            "Application factory failed.");

        try
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => DedicatedServerHost.RunAsync(
                    runtime =>
                    {
                        capturedRuntime = runtime;
                        capturedContent = runtime.Services.Content;

                        throw factoryException;
                    },
                    new DedicatedServerHostOptions
                    {
                        AssetsDirectory = assetsDirectory
                    }));

            Assert.Same(factoryException, exception);

            Assert.NotNull(capturedRuntime);
            Assert.NotNull(capturedContent);

            Assert.Throws<ObjectDisposedException>(
                () => capturedRuntime!.EcsWorld.CreateEntity());

            Assert.Throws<ObjectDisposedException>(
                () => capturedContent!.Load<object>(
                    new AssetPath("not-loaded")));
        }
        finally
        {
            Directory.Delete(
                assetsDirectory,
                recursive: true);
        }
    }


    [Fact]
    public async Task RunAsync_WhenApplicationDisposeFails_StillDisposesRuntimeAndContent()
    {
        using var cancellation = new CancellationTokenSource();

        var assetsDirectory = Path.Combine(
            Path.GetTempPath(),
            "VibeEngine.ServerHost",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(assetsDirectory);

        EngineRuntime? capturedRuntime = null;
        IContentManager? capturedContent = null;

        var disposeException = new InvalidOperationException(
            "Application disposal failed.");

        var application = new DisposeFailingApplication(
            cancellation,
            disposeException);

        try
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => DedicatedServerHost.RunAsync(
                    runtime =>
                    {
                        capturedRuntime = runtime;
                        capturedContent = runtime.Services.Content;

                        return application;
                    },
                    new DedicatedServerHostOptions
                    {
                        AssetsDirectory = assetsDirectory,
                        UpdateInterval = TimeSpan.FromMilliseconds(1)
                    },
                    cancellation.Token));

            Assert.Same(disposeException, exception);
            Assert.Equal(1, application.DisposeCount);

            Assert.NotNull(capturedRuntime);
            Assert.NotNull(capturedContent);

            Assert.Throws<ObjectDisposedException>(
                () => capturedRuntime!.EcsWorld.CreateEntity());

            Assert.Throws<ObjectDisposedException>(
                () => capturedContent!.Load<object>(
                    new AssetPath("not-loaded")));
        }
        finally
        {
            Directory.Delete(
                assetsDirectory,
                recursive: true);
        }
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


    [Fact]
    public async Task RunAsync_WhenShutdownAndDisposeFail_StillDisposesRuntimeAndContent()
    {
        using var cancellation = new CancellationTokenSource();

        var assetsDirectory = Path.Combine(
            Path.GetTempPath(),
            "VibeEngine.ServerHost",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(assetsDirectory);

        EngineRuntime? capturedRuntime = null;
        IContentManager? capturedContent = null;

        var shutdownException = new InvalidOperationException(
            "Application shutdown failed.");

        var disposeException = new InvalidOperationException(
            "Application disposal failed.");

        var application = new ShutdownAndDisposeFailingApplication(
            cancellation,
            shutdownException,
            disposeException);

        try
        {
            var exception = await Assert.ThrowsAsync<AggregateException>(
                () => DedicatedServerHost.RunAsync(
                    runtime =>
                    {
                        capturedRuntime = runtime;
                        capturedContent = runtime.Services.Content;

                        return application;
                    },
                    new DedicatedServerHostOptions
                    {
                        AssetsDirectory = assetsDirectory,
                        UpdateInterval = TimeSpan.FromMilliseconds(1)
                    },
                    cancellation.Token));

            var errors = exception.Flatten().InnerExceptions;

            Assert.Contains(
                errors,
                e => ReferenceEquals(e, shutdownException));

            Assert.Contains(
                errors,
                e => ReferenceEquals(e, disposeException));

            Assert.Equal(1, application.ShutdownCount);
            Assert.Equal(1, application.DisposeCount);

            Assert.NotNull(capturedRuntime);
            Assert.NotNull(capturedContent);

            Assert.Throws<ObjectDisposedException>(
                () => capturedRuntime!.EcsWorld.CreateEntity());

            Assert.Throws<ObjectDisposedException>(
                () => capturedContent!.Load<object>(
                    new AssetPath("not-loaded")));
        }
        finally
        {
            Directory.Delete(
                assetsDirectory,
                recursive: true);
        }
    }


    private sealed class ShutdownAndDisposeFailingApplication :
        IApplication,
        IDisposable
    {
        private readonly CancellationTokenSource _cancellation;
        private readonly Exception _shutdownException;
        private readonly Exception _disposeException;

        public int ShutdownCount { get; private set; }
        public int DisposeCount { get; private set; }

        public ShutdownAndDisposeFailingApplication(
            CancellationTokenSource cancellation,
            Exception shutdownException,
            Exception disposeException)
        {
            _cancellation = cancellation;
            _shutdownException = shutdownException;
            _disposeException = disposeException;
        }

        public void Initialize()
        {
        }

        public void Update(TimeSnapshot time)
        {
            _cancellation.Cancel();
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
            throw _disposeException;
        }
    }


    private sealed class DisposeFailingApplication :
        IApplication,
        IDisposable
    {
        private readonly CancellationTokenSource _cancellation;
        private readonly Exception _disposeException;

        public int DisposeCount { get; private set; }

        public DisposeFailingApplication(
            CancellationTokenSource cancellation,
            Exception disposeException)
        {
            _cancellation = cancellation;
            _disposeException = disposeException;
        }

        public void Initialize()
        {
        }

        public void Update(TimeSnapshot time)
        {
            _cancellation.Cancel();
        }

        public void FixedUpdate(SimulationTime time)
        {
        }

        public void Render(double interpolationAlpha)
        {
        }

        public void Shutdown()
        {
        }

        public void Dispose()
        {
            DisposeCount++;
            throw _disposeException;
        }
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

    private sealed class ServerContentProbeGame : EngineGame
    {
        private readonly CancellationTokenSource _cancellation;
        private readonly Action<IContentManager, ScriptDefinition> _onLoaded;

        public ServerContentProbeGame(
            EngineRuntime runtime,
            CancellationTokenSource cancellation,
            Action<IContentManager, ScriptDefinition> onLoaded)
            : base(runtime)
        {
            _cancellation = cancellation;
            _onLoaded = onLoaded;
        }

        protected override void OnInitialize()
        {
            var content = Runtime.Services.Content;

            var definition = content.Load<ScriptDefinition>(
                new AssetPath("Scripts/Server.script.json"));

            _onLoaded(content, definition);
        }

        protected override void OnUpdate(TimeSnapshot time)
        {
            _cancellation.Cancel();
        }
    }
}