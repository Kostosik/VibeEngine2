using Engine.Audio;
using Engine.Content;
using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Application;
using Engine.Core.Assets;
using Engine.Graphics.Resources;
using Engine.Input;
using Engine.Platform;
using Engine.Runtime;
using Engine.Serialization.Content;
using System.Runtime.ExceptionServices;
using Engine.Runtime.Audio.Content;

namespace Engine.Hosting.Desktop;

public static class DesktopGameHost
{
    /// <summary>
    /// Runs an application using the standard desktop services.
    /// The application controls its own lifecycle and runtime usage.
    /// </summary>
    public static void Run(
        Func<DesktopGameHostContext, IApplication> createApplication,
        DesktopGameHostOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(createApplication);

        options ??= new DesktopGameHostOptions();

        ArgumentException.ThrowIfNullOrWhiteSpace(options.Title);

        if (options.Width <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options.Width));
        }

        if (options.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options.Height));
        }

        ArgumentNullException.ThrowIfNull(options.RuntimeOptions);
        ArgumentNullException.ThrowIfNull(options.Audio);
        var assetsDirectory = Path.GetFullPath(
            options.AssetsDirectory
            ?? Path.Combine(
                AppContext.BaseDirectory,
                "Assets"));

        Directory.CreateDirectory(assetsDirectory);

        var graphicsBackends =
            new DesktopGraphicsBackendRegistry();

        options.ConfigureGraphicsBackends?.Invoke(
            graphicsBackends);

        var platformBackends =
            new DesktopPlatformBackendRegistry();

        options.ConfigurePlatformBackends?.Invoke(
            platformBackends);

        using IDesktopWindow window = CreateWindow(
            options,
            graphicsBackends,
            platformBackends);

        window.Initialize();

        var assetSource = new FileAssetSource(
            assetsDirectory);

        var contentCatalog = new FileContentCatalog(
            assetsDirectory);

        var contentLoaders = new ContentLoaderRegistry();

        contentLoaders.RegisterBuiltInLoaders();

        contentLoaders.Register(
            new ImageTextureContentLoader());

        if (options.Audio.Mode != AudioAvailabilityMode.Disabled &&
            options.Audio.DataMode == DesktopAudioDataMode.ContentPipeline)
        {
            contentLoaders.RegisterAudioLoaders();
        }

        options.ConfigureContentLoaders?.Invoke(
            contentLoaders);

        var content = new ContentManager(
            assetSource,
            contentCatalog,
            contentLoaders);

        using var contentLifetime =
            new ContentLifetime(content);

        var audio = DesktopAudioComposition.Create(
            assetSource,
            options.Audio,
            content);

        using var audioLifetime =
            new AudioLifetime(audio);

        var inputActions =
            options.InputActions ?? new InputActionMap();

        var input = new ActionInput(
            window.InputBackend,
            inputActions);

        var runtimeServices = new EngineRuntimeServices(
            window.GraphicsDevice,
            input,
            window.Camera,
            audio,
            content,
            inputActions,
            pointerInput: window.InputBackend as IPointerInput,
            textInput: window.TextInput);

        using var runtime = new EngineRuntime(
            options.RuntimeOptions,
            runtimeServices);

        using var context = new DesktopGameHostContext(
            runtime,
            assetSource,
            content,
            inputActions,
            window);

        var application = createApplication(context)
            ?? throw new InvalidOperationException(
                "The application factory returned null.");

        var hostedApplication = new HostedApplication(application);

        var gameLoop = new GameLoop(
            hostedApplication,
            runtime.SimulationRate,
            runtime.GameLoopOptions);
        runtime.AttachGameLoopDiagnostics(gameLoop);
        if (runtime.DebugRegistry is not null)
        {
            runtime.AttachGameLoopController(gameLoop);
        }

        try
        {
            gameLoop.Initialize();

            window.Run(gameLoop);
        }
        finally
        {
            try
            {
                if (gameLoop.IsInitialized &&
                    !gameLoop.IsShutdown)
                {
                    gameLoop.Shutdown();
                }
            }
            finally
            {
                hostedApplication.Dispose();
            }
        }
    }

    /// <summary>
    /// Compatibility overload for games using EngineGame.
    /// </summary>
    public static void Run<TGame>(
        Func<EngineRuntime, TGame> createGame,
        DesktopGameHostOptions? options = null)
        where TGame : EngineGame
    {
        ArgumentNullException.ThrowIfNull(createGame);

        Run(
            context => createGame(context.Runtime),
            options);
    }

    private static IDesktopWindow CreateWindow(
    DesktopGameHostOptions options,
    DesktopGraphicsBackendRegistry graphicsBackends,
    DesktopPlatformBackendRegistry platformBackends)
    {
        var graphicsBackend = graphicsBackends.Get(
            options.GraphicsBackend);

        var platformBackend = platformBackends.Get(
            options.PlatformBackend);

        if (!platformBackend.SupportedGraphicsContexts.Contains(
            graphicsBackend.ContextKind))
        {
            throw new NotSupportedException(
                $"Platform '{platformBackend.Kind}' does not support " +
                $"graphics context '{graphicsBackend.ContextKind}'.");
        }

        var windowOptions = new PlatformWindowOptions
        {
            Width = options.Width,
            Height = options.Height,
            Title = options.Title,
            Fullscreen = options.Fullscreen,
            VSync = options.VSync,
            GraphicsContext = graphicsBackend.ContextKind
        };

        var platformWindow = platformBackend.WindowFactory.Create(
            windowOptions);

        try
        {
            return new DesktopWindow(
                platformWindow,
                platformBackend.GraphicsContextFactory,
                graphicsBackend.ContextKind,
                graphicsBackend.DeviceFactory);
        }
        catch
        {
            platformWindow.Dispose();
            throw;
        }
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

            Exception? shutdownException = null;

            try
            {
                _inner.Shutdown();
            }
            catch (Exception exception)
            {
                shutdownException = exception;
            }

            try
            {
                Dispose();
            }
            catch (Exception disposeException)
            {
                if (shutdownException is not null)
                {
                    throw new AggregateException(
                        "The application failed during shutdown and disposal.",
                        shutdownException,
                        disposeException);
                }

                throw;
            }

            if (shutdownException is not null)
            {
                ExceptionDispatchInfo
                    .Capture(shutdownException)
                    .Throw();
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

    private sealed class ContentLifetime : IDisposable
    {
        private readonly ContentManager _content;

        public ContentLifetime(ContentManager content)
        {
            _content = content;
        }

        public void Dispose()
        {
            _content.DisposeAsync()
                .AsTask()
                .GetAwaiter()
                .GetResult();
        }
    }

    private sealed class AudioLifetime : IDisposable
    {
        private readonly IAudioManager? _audio;

        public AudioLifetime(IAudioManager? audio)
        {
            _audio = audio;
        }

        public void Dispose()
        {
            if (_audio is null)
            {
                return;
            }

            _audio.ShutdownAsync()
                .AsTask()
                .GetAwaiter()
                .GetResult();
        }
    }
}