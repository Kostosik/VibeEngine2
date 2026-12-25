using Engine.Camera;
using Engine.Core.Application;
using Engine.Core.Math;
using Engine.Core.Time;
using Engine.Input;
using Engine.Runtime;
using Engine.Tests.Input;
using Engine.Tests.UI.Helpers;

namespace Engine.Tests.Runtime;

public sealed class EngineGameUiLifecycleTests
{
    [Fact]
    public void Update_EvaluatesActionsAfterUiConsumption()
    {
        using var graphics =
            new RecordingGraphicsDevice(
                new TestFontManager());

        var camera = new Camera2D(
            new Vector2(800, 600));

        var backend = new TestInputBackend();
        var map = new InputActionMap();

        var action = new InputAction("Move");
        var binding = new InputBinding("Keyboard.W");

        map.Bind(action, binding);

        var input = new ActionInput(backend, map);

        using var runtime = new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            },
            new EngineRuntimeServices(
                graphics,
                input,
                camera,
                map));

        var game = new ProbeGame(runtime);

        game.Initialize();

        backend.Set(binding, 1.0f);

        game.Probe.UpdateAction = () =>
        {
            Assert.Equal(1, backend.UpdateCount);

            Assert.Equal(1.0f, backend.GetValue(binding));

            Assert.False(input.IsDown(action));

            game.Probe.ConsumedDevices =
                InputDeviceCategory.Keyboard;
        };

        var gameUpdated = false;

        game.UpdateAction = () =>
        {
            gameUpdated = true;

            Assert.False(input.IsDown(action));
            Assert.False(input.IsPressed(action));
        };

        game.Update(default);
        Assert.Equal(1, backend.UpdateCount);
        Assert.True(gameUpdated);

        game.Shutdown();
    }

    [Fact]
    public void Ui_FollowsGameLifecycle()
    {
        using var graphics =
            new RecordingGraphicsDevice(
                new TestFontManager());

        var camera = new Camera2D(
            new Vector2(800, 600));

        using var runtime =
            CreateRuntime(graphics, camera);

        var game = new ProbeGame(runtime);

        game.Initialize();

        var time = new TimeSnapshot(
            Duration.FromMilliseconds(16),
            Duration.FromMilliseconds(16),
            new Tick(1));

        game.Update(time);
        game.Render(0.0);

        camera.SetViewportSize(
            new Vector2(1280, 720));

        game.Update(time);
        game.Render(0.0);

        game.Shutdown();
        game.Shutdown();

        Assert.Equal(
            new[]
            {
                "CreateUi",
                "Resize:800x600",
                "Initialize",
                "Ui.Update",
                "Game.Update",
                "Game.Render",
                "Ui.Render",
                "Resize:1280x720",
                "Ui.Update",
                "Game.Update",
                "Game.Render",
                "Ui.Render",
                "Shutdown",
                "Ui.Dispose"
            },
            game.Calls);

        Assert.Equal(
            0.016,
            game.Probe.LastDeltaSeconds,
            precision: 8);

        Assert.True(runtime.IsShutdown);
        Assert.False(graphics.IsDisposed);
    }

    [Fact]
    public void HeadlessGame_DoesNotCreateUi()
    {
        using var runtime = new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        var game = new ProbeGame(runtime);

        game.Initialize();
        game.Update(default);
        game.Render(0.0);
        game.Shutdown();

        Assert.Equal(
            new[]
            {
                "Initialize",
                "Game.Update",
                "Shutdown"
            },
            game.Calls);
    }

    [Fact]
    public void Initialize_WhenGameThrows_DisposesUi()
    {
        using var graphics =
            new RecordingGraphicsDevice(
                new TestFontManager());

        using var runtime = CreateRuntime(
            graphics,
            new Camera2D(new Vector2(800, 600)));

        var originalException =
            new InvalidOperationException(
                "Initialization failed.");

        var game = new ProbeGame(runtime)
        {
            InitializeException = originalException
        };

        game.Probe.DisposeException =
            new InvalidOperationException(
                "UI cleanup failed.");

        var exception =
            Assert.Throws<InvalidOperationException>(
                game.Initialize);

        Assert.Same(originalException, exception);
        Assert.True(runtime.IsShutdown);
        Assert.Equal(1, game.Probe.DisposeCount);

        game.Shutdown();

        Assert.Equal(1, game.Probe.DisposeCount);
    }

    [Fact]
    public void Shutdown_WhenBothCallbacksThrow_PreservesErrors()
    {
        using var graphics =
            new RecordingGraphicsDevice(
                new TestFontManager());

        using var runtime = CreateRuntime(
            graphics,
            new Camera2D(new Vector2(800, 600)));

        var shutdownException =
            new InvalidOperationException(
                "Game shutdown failed.");

        var disposeException =
            new InvalidOperationException(
                "UI cleanup failed.");

        var game = new ProbeGame(runtime)
        {
            ShutdownException = shutdownException
        };

        game.Probe.DisposeException =
            disposeException;

        game.Initialize();

        var exception =
            Assert.Throws<AggregateException>(
                game.Shutdown);

        Assert.Collection(
            exception.InnerExceptions,
            error => Assert.Same(
                shutdownException, error),
            error => Assert.Same(
                disposeException, error));

        Assert.True(runtime.IsShutdown);

        game.Shutdown();

        Assert.Equal(1, game.Probe.DisposeCount);
    }

    private static EngineRuntime CreateRuntime(
        RecordingGraphicsDevice graphics,
        Camera2D camera)
    {
        return new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            },
            new EngineRuntimeServices(
                graphics,
                camera));
    }

    private sealed class ProbeGame : EngineGame
    {
        public List<string> Calls { get; } = new();

        public ProbeUiRuntime Probe { get; }
        public Action? UpdateAction { get; set; }
        public Exception? InitializeException
        {
            get;
            init;
        }

        public Exception? ShutdownException
        {
            get;
            init;
        }

        public ProbeGame(EngineRuntime runtime)
            : base(runtime)
        {
            Probe = new ProbeUiRuntime(Calls);
        }

        protected override IUiRuntime? CreateUi()
        {
            Calls.Add("CreateUi");

            return Probe;
        }

        protected override void OnInitialize()
        {
            Calls.Add("Initialize");

            if (InitializeException is not null)
            {
                throw InitializeException;
            }
        }

        protected override void OnUpdate(
            TimeSnapshot time)
        {
            Calls.Add("Game.Update");
            UpdateAction?.Invoke();
        }

        protected override void OnRender(
            double interpolationAlpha)
        {
            Calls.Add("Game.Render");
        }

        protected override void OnShutdown()
        {
            Calls.Add("Shutdown");

            if (ShutdownException is not null)
            {
                throw ShutdownException;
            }
        }
    }

    private sealed class ProbeUiRuntime :
    IUiRuntime,
    IInputConsumption
    {
        public InputDeviceCategory ConsumedDevices { get; set; }

        public Action? UpdateAction { get; set; }
        private readonly List<string> _calls;

        public int DisposeCount { get; private set; }

        public double LastDeltaSeconds
        {
            get;
            private set;
        }

        public Exception? DisposeException
        {
            get;
            set;
        }

        public ProbeUiRuntime(List<string> calls)
        {
            _calls = calls;
        }

        public void Resize(int width, int height)
        {
            _calls.Add($"Resize:{width}x{height}");
        }

        public void Update(double deltaSeconds)
        {
            LastDeltaSeconds = deltaSeconds;

            _calls.Add("Ui.Update");
            UpdateAction?.Invoke();
        }

        public void Render()
        {
            _calls.Add("Ui.Render");
        }

        public void Dispose()
        {
            DisposeCount++;

            _calls.Add("Ui.Dispose");

            if (DisposeException is not null)
            {
                throw DisposeException;
            }
        }
    }
}