using Engine.Audio;
using Engine.Audio.Components;
using Engine.Audio.Null;
using Engine.Camera;
using Engine.Content;
using Engine.Content.Assets;
using Engine.Content.Loading;
using Engine.Core.Application;
using Engine.Core.Assets;
using Engine.Core.Diagnostics;
using Engine.Core.Math;
using Engine.Core.Systems;
using Engine.Core.Time;
using Engine.ECS.Components;
using Engine.Graphics;
using Engine.Graphics.Commands;
using Engine.Graphics.Fonts;
using Engine.Graphics.Rendering;
using Engine.Graphics.Rendering.RenderGraph;
using Engine.Graphics.Resources;
using Engine.Input;
using Engine.Particles;
using Engine.Physics;
using Engine.Physics.Components;
using Engine.Physics.Shapes;
using Engine.Runtime;
using Engine.Scripting;
using Engine.Worlds.Chunks;
using Engine.Worlds.Spatial;
using Engine.Worlds.Tiles;


namespace Engine.Tests.Runtime;

public sealed class EngineRuntimeTests
{
    [Fact]
    public void HeadlessRuntimeExposesGameLoopStatistics()
    {
        var options = new EngineRuntimeOptions
        {
            ToolingEnabled = false,

            GameLoop = new GameLoopOptions
            {
                MaxFrameDelta = Duration.FromMilliseconds(225),
                MaxFixedStepsPerFrame = 2,
                OverloadPolicy =
                    SimulationOverloadPolicy.PreserveBacklog
            }
        };

        using var runtime = new EngineRuntime(options);

        Assert.Null(runtime.LastGameLoopStatistics);

        Assert.Same(
            options.GameLoop,
            runtime.GameLoopOptions);

        var loop = new GameLoop(
            new Engine.Tests.Application.TestApplication(),
            runtime.SimulationRate,
            runtime.GameLoopOptions);

        runtime.AttachGameLoopDiagnostics(loop);

        loop.Initialize();

        try
        {
            loop.Update(Duration.FromMilliseconds(325));

            Assert.True(
                runtime.LastGameLoopStatistics.HasValue);

            var statistics =
                runtime.LastGameLoopStatistics.Value;

            Assert.Equal(
                loop.LastUpdateStatistics,
                statistics);

            Assert.True(statistics.IsOverloaded);
            Assert.Equal(2, statistics.FixedSteps);

            Assert.Equal(
                Duration.FromMilliseconds(125),
                statistics.Accumulator);

            Assert.Equal(
                Duration.Zero,
                statistics.DroppedSimulationTime);
        }
        finally
        {
            loop.Shutdown();
        }
    }

    [Fact]
    public void RuntimeConfiguresEventDispatchLimit()
    {
        using var runtime = new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false,
                MaxEventsPerDispatch = 123
            });

        Assert.Equal(
            123,
            runtime.Events.MaxEventsPerDispatch);
    }

    [Fact]
    public void RuntimeRejectsDuplicateGameLoopDiagnostics()
    {
        using var runtime = new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        var loop = new GameLoop(
            new Engine.Tests.Application.TestApplication(),
            runtime.SimulationRate);

        runtime.AttachGameLoopDiagnostics(loop);

        Assert.Throws<InvalidOperationException>(
            () => runtime.AttachGameLoopDiagnostics(loop));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HeadlessRuntime_TeardownClearsPhysicsContacts(bool dispose)
    {
        using var runtime = new EngineRuntime(new EngineRuntimeOptions { ToolingEnabled = false });
        runtime.Initialize();
        for (var x = 0; x < 2; x++)
        {
            var entity = runtime.EcsWorld.CreateEntity();
            runtime.EcsWorld.Add(entity, new WorldTransform2D(
                new FixedVector2(Fixed32.FromInt(x), Fixed32.Zero)));
            runtime.EcsWorld.Add(entity, new Collider2D(new CircleShape2D(Fixed32.One)));
            runtime.EcsWorld.Add(entity, PhysicsBody2D.Static());
        }

        runtime.Physics.FixedUpdate(new FixedSystemContext(
            new SimulationTime(Fixed32.FromRatio(1, 20), new Tick(1))));
        Assert.Single(runtime.Physics.Contacts);

        if (dispose)
            runtime.Dispose();
        else
            runtime.Shutdown();

        Assert.Empty(runtime.Physics.Contacts);
        Assert.Empty(runtime.Physics.ContactEvents);
    }

    [Fact]
    public void ContentOnlyServices_ExposeContentWithoutClientCapabilities()
    {
        using var content = new ContentManager(
            new EmptyAssetSource(),
            new EmptyContentCatalog(),
            new ContentLoaderRegistry());

        var services = new EngineRuntimeServices(content);

        Assert.True(services.HasContent);
        Assert.False(services.HasGraphics);
        Assert.False(services.HasInput);
        Assert.False(services.HasCamera);
        Assert.False(services.HasAudio);
        Assert.False(services.HasRenderingServices);

        Assert.Same(content, services.Content);
        Assert.NotNull(services.InputActions);

        Assert.Throws<InvalidOperationException>(
            () => _ = services.Graphics);

        Assert.Throws<InvalidOperationException>(
            () => _ = services.Audio);
    }

    [Fact]
    public void EmptyServices_ExposeHeadlessCapabilities()
    {
        var services = new EngineRuntimeServices();

        Assert.False(services.HasGraphics);
        Assert.False(services.HasInput);
        Assert.False(services.HasCamera);
        Assert.False(services.HasAudio);
        Assert.False(services.HasContent);
        Assert.False(services.HasRenderingServices);
        Assert.NotNull(services.InputActions);

        Assert.Throws<InvalidOperationException>(
            () => _ = services.Graphics);

        Assert.Throws<InvalidOperationException>(
            () => _ = services.Audio);
    }

    [Fact]
    public void ConfiguredServices_ExposeRenderingCapabilities()
    {
        using var runtime = CreateRuntime();

        Assert.True(runtime.Services.HasRenderingServices);
    }

    [Fact]
    public void HeadlessRuntime_Update_SkipsUnavailableClientSystems()
    {
        using var runtime =
            new EngineRuntime(
                new EngineRuntimeOptions
                {
                    ToolingEnabled = false
                });

        var entity = runtime.EcsWorld.CreateEntity();

        runtime.EcsWorld.Add(
            entity,
            new AudioSourceComponent());

        runtime.EcsWorld.Add(
            entity,
            new AudioListenerComponent());

        runtime.EcsWorld.Add(
            entity,
            new ParticleEffectComponent());

        runtime.Initialize();

        runtime.Update(default);
    }

    [Fact]
    public void Profiling_IsDisabledUntilExplicitlyStarted()
    {
        using var runtime = CreateRuntime();

        Assert.NotNull(runtime.Profiler);
        Assert.False(runtime.IsProfiling);
        Assert.Null(runtime.SchedulerProfiler);
        Assert.Null(runtime.FrameTimingProfiler);

        runtime.StartProfiling();

        Assert.True(runtime.IsProfiling);
        Assert.NotNull(runtime.SchedulerProfiler);
        Assert.NotNull(runtime.FrameTimingProfiler);
        Assert.True(runtime.FrameTimingProfiler.IsCapturing);

        var frameProfiler = runtime.FrameTimingProfiler;

        runtime.StopProfiling();

        Assert.False(runtime.IsProfiling);
        Assert.Null(runtime.SchedulerProfiler);

        // Экземпляр сохраняется, сбор данных выключен.
        Assert.Same(frameProfiler, runtime.FrameTimingProfiler);
        Assert.False(frameProfiler.IsCapturing);

        // Повторный запуск использует тот же экземпляр.
        runtime.StartProfiling();

        Assert.True(runtime.IsProfiling);
        Assert.Same(frameProfiler, runtime.FrameTimingProfiler);
        Assert.True(frameProfiler.IsCapturing);

        runtime.StopProfiling();

        Assert.False(runtime.IsProfiling);
        Assert.False(frameProfiler.IsCapturing);
        Assert.Null(runtime.SchedulerProfiler);
    }

    [Fact]
    public void StartProfiling_AttachesRecorderToGameLoop()
    {
        using var runtime = CreateRuntime();

        var loop = new GameLoop(
            new Engine.Tests.Application.TestApplication(),
            runtime.SimulationRate,
            new Engine.Tests.Application.TestClock(),
            Duration.FromMilliseconds(250),
            8);

        runtime.AttachGameLoopController(loop);

        Assert.Null(loop.FrameTimingRecorder);

        runtime.StartProfiling();

        Assert.Same(
            runtime.FrameTimingProfiler,
            loop.FrameTimingRecorder);

        runtime.StopProfiling();

        Assert.Null(loop.FrameTimingRecorder);
    }

    [Fact]
    public void StartProfiling_RejectsRuntimeWithoutTooling()
    {
        using var runtime = CreateRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        Assert.Throws<InvalidOperationException>(
            () => runtime.StartProfiling());

        Assert.False(runtime.IsProfiling);

        // Остановка без активной сессии безопасна.
        runtime.StopProfiling();
    }

    [Fact]
    public void Shutdown_StopsActiveProfiling()
    {
        using var runtime = CreateRuntime();

        runtime.Initialize();
        runtime.StartProfiling();

        Assert.True(runtime.IsProfiling);

        runtime.Shutdown();

        Assert.False(runtime.IsProfiling);
        Assert.Null(runtime.SchedulerProfiler);
    }

    [Fact]
    public void Dispose_StopsActiveProfiling()
    {
        var runtime = CreateRuntime();

        runtime.StartProfiling();

        Assert.True(runtime.IsProfiling);

        runtime.Dispose();

        Assert.False(runtime.Profiler!.IsCapturing);
        Assert.Null(runtime.SchedulerProfiler);
    }


    [Fact]
    public void Constructor_WithoutServices_RejectsEnabledTooling()
    {
        var options = new EngineRuntimeOptions
        {
            ToolingEnabled = true
        };

        Assert.Throws<ArgumentException>(
            () => new EngineRuntime(options));
    }

    [Fact]
    public void ScriptFault_IsReportedAndDoesNotStopHealthyScripts()
    {
        using var runtime = CreateRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        var brokenScript = new ThrowingRuntimeScript();
        var healthyScript = new RuntimeTestScript();

        runtime.ScriptRegistry.Register(
            "test.runtime-broken",
            () => brokenScript);

        runtime.ScriptRegistry.Register(
            "test.runtime-healthy",
            () => healthyScript);

        runtime.Initialize();

        var brokenEntity = runtime.EcsWorld.CreateEntity();
        var healthyEntity = runtime.EcsWorld.CreateEntity();

        runtime.Scripts.Attach(
            brokenEntity,
            "test.runtime-broken");

        runtime.Scripts.Attach(
            healthyEntity,
            "test.runtime-healthy");

        runtime.Update(default);

        Assert.Equal(1, healthyScript.UpdateCount);

        var diagnostic = Assert.Single(
            runtime.DiagnosticCollector.Diagnostics);

        Assert.Equal(
            DiagnosticLevel.Error,
            diagnostic.Level);

        Assert.Equal(
            "Engine.Script.ExecutionFault",
            diagnostic.Code);

        Assert.Contains(
            "test.runtime-broken",
            diagnostic.Message);

        // Ошибочный скрипт больше не должен выполняться,
        // а исправный должен продолжать работу.
        runtime.Update(default);

        Assert.Equal(2, healthyScript.UpdateCount);

        Assert.Single(
            runtime.DiagnosticCollector.Diagnostics);
    }

    [Fact]
    public void Dispose_DoesNotDisposeInjectedAudioService()
    {
        var audio = new FakeAudioManager();

        using var content = new ContentManager(
            new EmptyAssetSource(),
            new EmptyContentCatalog(),
            new ContentLoaderRegistry());

        var services = new EngineRuntimeServices(
            new FakeGraphicsDevice(),
            new FakeInput(),
            new Camera2D(
                new Engine.Core.Math.Vector2(1280, 720)),
            audio,
            content);

        using var runtime = new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            },
            services);

        runtime.Dispose();

        Assert.Equal(0, audio.DisposeCount);
    }

    [Fact]
    public void Dispose_CanBeCalledMultipleTimes()
    {
        var runtime = CreateRuntime();

        runtime.Dispose();

        Assert.Null(
            Record.Exception(() => runtime.Dispose()));
    }

    [Fact]
    public void Dispose_DisablesDebugConsoleExecution()
    {
        var runtime = CreateRuntime();

        var console = runtime.Console
            ?? throw new InvalidOperationException(
                "Debug console is not configured.");

        runtime.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () => console.Execute("pause"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Update_SupportsOptionalAudioService(
    bool audioEnabled)
    {
        var assets = new EmptyAssetSource();

        using var audio = audioEnabled
            ? new AudioManager(assets, new NullAudioDevice())
            : null;

        using var content = new ContentManager(
            assets,
            new EmptyContentCatalog(),
            new ContentLoaderRegistry());

        var services = new EngineRuntimeServices(
            new FakeGraphicsDevice(),
            new FakeInput(),
            new Camera2D(new Vector2(1280, 720)),
            audio,
            content);

        using var runtime = new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            },
            services);

        Assert.Equal(
            audioEnabled,
            runtime.Services.HasAudio);

        if (audioEnabled)
        {
            Assert.Same(audio, runtime.Services.Audio);

            Assert.Equal(
                AudioCapabilities.None,
                runtime.Services.Audio.Capabilities);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(
                () => _ = runtime.Services.Audio);
        }

        var entity = runtime.EcsWorld.CreateEntity();

        runtime.EcsWorld.Add(
            entity,
            new WorldTransform2D());

        runtime.EcsWorld.Add(
            entity,
            new AudioListenerComponent(gain: 0.5f));

        runtime.Initialize();

        runtime.Update(default);
        runtime.Update(default);

        runtime.Dispose();

        // Runtime не владеет переданным аудиосервисом.
        if (audio is not null)
        {
            audio.Update();

            using var listener = audio.CreateListener();

            listener.SetGain(1f);
        }
    }

    [Fact]
    public void Update_UpdatesAudioWithoutAudioComponents()
    {
        using var runtime = CreateRuntime();

        var audio = Assert.IsType<FakeAudioManager>(
            runtime.Services.Audio);

        runtime.Initialize();

        runtime.Update(default);

        Assert.Equal(1, audio.UpdateCount);

        runtime.Update(default);

        Assert.Equal(2, audio.UpdateCount);
    }

    [Fact]
    public void Dispose_DisablesSchedulerAndClearsExecutionSubscriptions()
    {
        var runtime = CreateRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        runtime.Initialize();

        var executionCount = 0;

        runtime.Scheduler.SystemExecuting +=
            _ => executionCount++;

        runtime.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () => runtime.Scheduler.Update(default));

        Assert.Equal(0, executionCount);

        Assert.Throws<ObjectDisposedException>(
            () => runtime.Scheduler.FixedUpdate(default));
    }

    [Fact]
    public void Dispose_DisablesDebugConsoleAndClearsExecutionSubscriptions()
    {
        var runtime = CreateRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = true
            });

        var console = runtime.Console!;
        var messageCount = 0;

        console.MessageWritten +=
            _ => messageCount++;

        Assert.NotEmpty(console.Sinks);

        runtime.Dispose();

        Assert.Empty(console.Sinks);

        Assert.Throws<ObjectDisposedException>(
            () => console.WriteLine("after disposal"));

        Assert.Equal(0, messageCount);
    }

    [Fact]
    public void Dispose_DisablesCommandDispatcherAndReleasesHandlers()
    {
        var runtime = CreateRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        var dispatcher = runtime.Simulation.CommandDispatcher;
        var commands = runtime.Commands;
        var handler = new RuntimeShutdownProbeCommandHandler();

        dispatcher.Register(handler);

        runtime.Dispose();

        // Старая ссылка на диспетчер не должна исполнять команды.
        commands.Enqueue(new RuntimeShutdownProbeCommand());

        Assert.Throws<ObjectDisposedException>(
            () => dispatcher.DispatchPending());

        Assert.Equal(0, handler.ExecutionCount);
    }


    private sealed class RuntimeShutdownProbeCommandHandler
        : Engine.Core.Commands.ICommandHandler<RuntimeShutdownProbeCommand>
    {
        public int ExecutionCount { get; private set; }

        public void Handle(RuntimeShutdownProbeCommand command)
        {
            ExecutionCount++;
        }
    }


    [Fact]
    public void Dispose_DisablesSimulationEvenWhenNeverInitialized()
    {
        var runtime = CreateRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        var simulation = runtime.Simulation;

        Assert.False(simulation.IsInitialized);
        Assert.False(simulation.IsShutdown);

        runtime.Dispose();

        Assert.True(simulation.IsShutdown);

        Assert.Throws<InvalidOperationException>(
            () => simulation.Initialize());
    }


    [Fact]
    public void Dispose_ClearsPendingRuntimeCommands()
    {
        var runtime = CreateRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        var commands = runtime.Commands;

        commands.Enqueue(new RuntimeShutdownProbeCommand());

        Assert.Equal(1, commands.Count);

        runtime.Dispose();

        Assert.Equal(0, commands.Count);

        // Повторное освобождение безопасно.
        runtime.Dispose();
    }

    private sealed record RuntimeShutdownProbeCommand
        : Engine.Core.Commands.ICommand;


    [Fact]
    public void Dispose_PreventsFurtherRuntimeEventBusUsage()
    {
        var runtime = CreateRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        var events = runtime.Events;

        runtime.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () => events.Publish(
                new RuntimeShutdownProbeEvent()));

        Assert.Throws<ObjectDisposedException>(
            () =>
            {
                events.Subscribe<RuntimeShutdownProbeEvent>(
                    _ => { });
            });

        Assert.Throws<ObjectDisposedException>(
            () => events.DispatchPending());
    }

    [Fact]
    public void Dispose_ClearsRuntimeEventSubscriptions()
    {
        var runtime = CreateRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        var events = runtime.Events;
        var receivedCount = 0;

        events.Subscribe<RuntimeShutdownProbeEvent>(
            _ => receivedCount++);

        runtime.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () => events.Publish(
                new RuntimeShutdownProbeEvent()));

        Assert.Equal(0, receivedCount);
    }


    [Fact]
    public void Dispose_ClearsPendingRuntimeEvents()
    {
        var runtime = CreateRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        var events = runtime.Events;

        events.Publish(new RuntimeShutdownProbeEvent());

        Assert.Equal(1, events.PendingCount);

        runtime.Dispose();

        Assert.Equal(0, events.PendingCount);

        // Повторное освобождение должно оставаться безопасным.
        runtime.Dispose();
    }

    private sealed record RuntimeShutdownProbeEvent
        : Engine.Core.Events.IEvent;


    [Fact]
    public void Dispose_DetachesGameLoopControllerAndRemovesLoopCommands()
    {
        using var runtime = CreateRuntime();

        var loop = new FakeGameLoopController();

        runtime.AttachGameLoopController(loop);

        var registry = runtime.DebugRegistry
            ?? throw new InvalidOperationException(
                "Debug registry is not configured.");

        var console = runtime.Console
            ?? throw new InvalidOperationException(
                "Debug console is not configured.");

        Assert.NotNull(runtime.DebugExecution);

        Assert.True(registry.TryGet("pause", out _));
        Assert.True(registry.TryGet("resume", out _));
        Assert.True(registry.TryGet("step", out _));

        runtime.Dispose();

        Assert.Null(runtime.DebugExecution);

        Assert.False(registry.TryGet("pause", out _));
        Assert.False(registry.TryGet("resume", out _));
        Assert.False(registry.TryGet("step", out _));
    }

    [Fact]
    public void RuntimeSchedulesScriptsAndDisposesThem()
    {
        using var runtime = CreateRuntime();

        var script = new RuntimeTestScript();

        runtime.ScriptRegistry.Register(
            "test.runtime",
            () => script);

        runtime.Initialize();

        var entity = runtime.EcsWorld.CreateEntity();

        runtime.Scripts.Attach(
            entity,
            "test.runtime");

        runtime.Update(default);
        runtime.FixedUpdate(default);

        Assert.Equal(1, script.UpdateCount);
        Assert.Equal(1, script.FixedUpdateCount);

        runtime.Dispose();

        Assert.Equal(1, script.DetachCount);
    }

    [Fact]
    public void StateHash_ChangesWhenChunkTilesOrSimulationStateChanges()
    {
        using var runtime =
            new EngineRuntime(
                new EngineRuntimeOptions
                {
                    ChunkSize = new ChunkSize(4, 4),
                    ToolingEnabled = false
                });

        runtime.Initialize();

        var position =
            new ChunkPosition(-2, 3);

        try
        {
            var emptyHash =
                runtime.GetStateHash();

            var chunk =
                runtime.World.CreateChunk(
                    position);

            var chunkHash =
                runtime.GetStateHash();

            Assert.NotEqual(
                emptyHash,
                chunkHash);

            chunk.Tiles.Set(
                new LocalPosition(1, 2),
                new Tile(42));

            var tileHash =
                runtime.GetStateHash();

            Assert.NotEqual(
                chunkHash,
                tileHash);

            runtime.World.Chunks
                .Get(position)
                .Lifecycle
                .SetSimulation(
                    ChunkSimulationState.Suspended);

            var suspendedHash =
                runtime.GetStateHash();

            Assert.NotEqual(
                tileHash,
                suspendedHash);
        }
        finally
        {
            ClearChunks(runtime);
        }
    }

    [Fact]
    public void Dispose_DisposesWorldChunksBeforeEcsWorld()
    {
        var runtime =
            new EngineRuntime(
                new EngineRuntimeOptions
                {
                    ChunkSize = new ChunkSize(4, 4),
                    ToolingEnabled = false
                });

        var chunk =
            runtime.World.CreateChunk(
                new ChunkPosition(2, -1));

        chunk.Tiles.Set(
            new LocalPosition(1, 1),
            new Tile(42));

        runtime.Dispose();

        Assert.Equal(
            0,
            runtime.World.ChunkCount);

        Assert.Throws<ObjectDisposedException>(
            () => chunk.Tiles.Get(
                new LocalPosition(1, 1)));

        Assert.Throws<ObjectDisposedException>(
            () => _ = runtime.EcsWorld.EntityCount);

        // Повторный Dispose безопасен.
        runtime.Dispose();
    }

    [Fact]
    public void StateHash_IgnoresChunkOrderPresentationAndResidency()
    {
        var options =
            new EngineRuntimeOptions
            {
                ChunkSize = new ChunkSize(4, 4),
                ToolingEnabled = false
            };

        using var first =
            new EngineRuntime(options);

        using var second =
            new EngineRuntime(options);

        first.Initialize();
        second.Initialize();

        var firstPosition =
            new ChunkPosition(-1, 3);

        var secondPosition =
            new ChunkPosition(2, -4);

        try
        {
            // Первый мир: чанки остаются загруженными.
            AddHashTestChunk(
                first,
                firstPosition,
                101,
                ChunkPresentationState.Relevant);

            AddHashTestChunk(
                first,
                secondPosition,
                202,
                ChunkPresentationState.Irrelevant);

            // Второй мир: порядок регистрации обратный.
            AddHashTestChunk(
                second,
                secondPosition,
                202,
                ChunkPresentationState.Relevant);

            AddHashTestChunk(
                second,
                firstPosition,
                101,
                ChunkPresentationState.Irrelevant);

            // Логическое содержимое не меняется при выгрузке.
            Assert.True(
                second.World.UnloadChunk(
                    firstPosition));

            Assert.Equal(
                first.GetStateHash(),
                second.GetStateHash());
        }
        finally
        {
            ClearChunks(first);
            ClearChunks(second);
        }
    }

    private static void AddHashTestChunk(
        EngineRuntime runtime,
        ChunkPosition position,
        uint tileValue,
        ChunkPresentationState presentation)
    {
        var chunk =
            runtime.World.CreateChunk(
                position);

        chunk.Tiles.Set(
            new LocalPosition(1, 1),
            new Tile(tileValue));

        var lifecycle =
            runtime.World.Chunks
                .Get(position)
                .Lifecycle;

        lifecycle.SetSimulation(
            ChunkSimulationState.Suspended);

        lifecycle.SetPresentation(
            presentation);
    }

    private static void ClearChunks(
        EngineRuntime runtime)
    {
        foreach (var record in
                 runtime.World.GetChunkRecords().ToArray())
        {
            if (record.Chunk is not null &&
                record.Lifecycle.Simulation !=
                    ChunkSimulationState.Suspended)
            {
                record.Lifecycle.SetSimulation(
                    ChunkSimulationState.Suspended);
            }

            runtime.World.RemoveChunk(
                record.Lifecycle.Position);
        }
    }

    [Fact]
    public void EngineRuntimeOptions_PreservesDefaults()
    {
        var options =
            new EngineRuntimeOptions();

        Assert.Equal(
            new ChunkSize(32, 32),
            options.ChunkSize);

        Assert.Equal(
            new SimulationRate(20),
            options.SimulationRate);

        Assert.Equal(
            4,
            options.Physics.Substeps);

        Assert.True(
            options.ToolingEnabled);
    }

    [Fact]
    public void RuntimeUsesConfiguredOptions()
    {
        var options =
            new EngineRuntimeOptions
            {
                ChunkSize =
                    new ChunkSize(64, 48),

                SimulationRate =
                    new SimulationRate(30),

                Physics =
                    new PhysicsSettings2D
                    {
                        VelocityIterations = 8
                    },

                ToolingEnabled = false
            };

        using var runtime =
            CreateRuntime(options);

        Assert.Equal(
            new ChunkSize(64, 48),
            runtime.World.ChunkSize);

        Assert.Equal(
            new SimulationRate(30),
            runtime.SimulationRate);

        Assert.Equal(
            8,
            runtime.PhysicsSettings.VelocityIterations);

        Assert.Null(
            runtime.Console);
    }

    [Fact]
    public void InitializeAndShutdownChangeRuntimeState()
    {
        using var runtime =
            CreateRuntime();

        Assert.False(
            runtime.IsInitialized);

        Assert.False(
            runtime.IsShutdown);

        runtime.Initialize();

        Assert.True(
            runtime.IsInitialized);

        Assert.False(
            runtime.IsShutdown);

        runtime.Shutdown();

        Assert.True(
            runtime.IsInitialized);

        Assert.True(
            runtime.IsShutdown);
    }

    [Fact]
    public void DisposeShutsDownInitializedRuntime()
    {
        var runtime =
            CreateRuntime();

        runtime.Initialize();

        runtime.Dispose();

        Assert.True(
            runtime.IsShutdown);

        runtime.Dispose();
    }

    [Fact]
    public void DebugCommandsControlGameLoop()
    {
        using var runtime =
            CreateRuntime();

        var loop =
            new FakeGameLoopController();

        runtime.AttachGameLoopController(
            loop);

        Assert.NotNull(
            runtime.DebugExecution);

        Assert.NotNull(
            runtime.Console);

        var pauseResult =
            runtime.Console!.Execute(
                "pause");

        Assert.True(
            pauseResult.Success);

        Assert.True(
            loop.IsPaused);

        var stepResult =
            runtime.Console.Execute(
                "step");

        Assert.True(
            stepResult.Success);

        Assert.Equal(
            1,
            loop.StepCount);

        var resumeResult =
            runtime.Console.Execute(
                "resume");

        Assert.True(
            resumeResult.Success);

        Assert.False(
            loop.IsPaused);
    }

    [Fact]
    public void DiagnosticsReachCollector()
    {
        using var runtime =
            CreateRuntime();

        runtime.DiagnosticReporter.Error(
            "Runtime.Test",
            "Test diagnostic.");

        Assert.Single(
            runtime.DiagnosticCollector.Diagnostics);

        var diagnostic =
            runtime.DiagnosticCollector.Diagnostics[0];

        Assert.Equal(
            DiagnosticLevel.Error,
            diagnostic.Level);

        Assert.Equal(
            "Engine.Runtime.Test",
            diagnostic.Code);

        Assert.Equal(
            "Test diagnostic.",
            diagnostic.Message);
    }

    [Fact]
    public void FatalErrorReportsCriticalDiagnosticAndThrows()
    {
        using var runtime =
            CreateRuntime();

        var exception =
            Assert.Throws<FatalEngineException>(
                () =>
                    runtime.FatalError.Throw(
                        "Runtime.Fatal",
                        "Fatal test."));

        Assert.Contains(
            "Runtime.Fatal",
            exception.Message);

        Assert.Single(
            runtime.DiagnosticCollector.Diagnostics);

        var diagnostic =
            runtime.DiagnosticCollector.Diagnostics[0];

        Assert.Equal(
            DiagnosticLevel.Critical,
            diagnostic.Level);

        Assert.Equal(
            "Engine.Runtime.Fatal",
            diagnostic.Code);

        Assert.Equal(
            "Fatal test.",
            diagnostic.Message);
    }

    [Fact]
    public void CustomFixedSystem_ExecutesAfterInitialization()
    {
        using var runtime =
            CreateRuntime();

        var system =
            new CountingFixedSystem();

        runtime.Scheduler.Add(
            system,
            SystemPhase.FixedUpdate);

        runtime.Initialize();

        runtime.FixedUpdate(
            new FixedSystemContext(
                new SimulationTime(
                    Fixed32.FromRatio(1, 20),
                    new Tick(1))));

        Assert.Equal(
            1,
            system.ExecutionCount);
    }

    [Fact]
    public void HeadlessRuntime_CanInitializeAndShutdownWithoutApplicationServices()
    {
        using var runtime =
            new EngineRuntime(
                new EngineRuntimeOptions
                {
                    ToolingEnabled = false
                });

        Assert.NotNull(runtime.EcsWorld);
        Assert.NotNull(runtime.World);
        Assert.NotNull(runtime.Simulation);
        Assert.NotNull(runtime.Physics);

        runtime.Initialize();

        Assert.True(runtime.IsInitialized);
        Assert.False(runtime.IsShutdown);

        runtime.Shutdown();

        Assert.True(runtime.IsShutdown);

        Assert.Throws<InvalidOperationException>(
            () => _ = runtime.Services.Graphics);
    }

    [Fact]
    public void Dispose_DisposesOwnedEcsWorld()
    {
        var runtime =
            CreateRuntime();

        var ecsWorld =
            runtime.EcsWorld;

        runtime.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () =>
            {
                _ =
                    ecsWorld.EntityCount;
            });
    }

    private sealed class CountingFixedSystem :
    IFixedUpdateSystem
    {
        public int ExecutionCount { get; private set; }

        public void FixedUpdate(
            FixedSystemContext context)
        {
            ExecutionCount++;
        }
    }

    private static EngineRuntime CreateRuntime(
        EngineRuntimeOptions? options = null)
    {
        var camera =
            new Camera2D(
                new Engine.Core.Math.Vector2(
                    1280,
                    720));

        var services =
            new EngineRuntimeServices(
                new FakeGraphicsDevice(),
                new FakeInput(),
                camera,
                new FakeAudioManager(),
                new ContentManager(
                    new EmptyAssetSource(),
                    new EmptyContentCatalog(),
                    new ContentLoaderRegistry()));

        return new EngineRuntime(
            options ?? new EngineRuntimeOptions(),
            services);
    }

    private sealed class EmptyAssetSource :
    IAssetSource
    {
        public ReadOnlyMemory<byte> Load(
            AssetPath path)
        {
            throw new FileNotFoundException(
                $"Test asset '{path}' does not exist.");
        }
    }

    private sealed class EmptyContentCatalog :
        IContentCatalog
    {
        public IReadOnlyList<ContentAsset> GetAssets()
        {
            return Array.Empty<ContentAsset>();
        }

        public bool Contains(
            AssetPath path)
        {
            return false;
        }

        public bool TryGet(
            AssetPath path,
            out ContentAsset? asset)
        {
            asset = null;

            return false;
        }

        public void Refresh()
        {
        }
    }

    private sealed class ThrowingRuntimeScript : IEntityScript
    {
        public void Update(
            ScriptContext context,
            TimeSnapshot time)
        {
            throw new InvalidOperationException(
                "Intentional runtime script failure.");
        }
    }

    private sealed class FakeAudioManager : IAudioManager
    {
        public int UpdateCount { get; private set; }
        public int DisposeCount { get; private set; }

        public IAudioListener CreateListener()
        {
            throw new NotSupportedException(
                "FakeAudioManager does not create audio listeners.");
        }
        public void PlayOneShot(IAudioBuffer buffer)
        {
            throw new NotSupportedException();
        }

        public void Update()
        {
            UpdateCount++;
        }
        public IAudioBuffer Load(AssetPath assetPath)
        {
            throw new NotSupportedException(
                "FakeAudioManager does not load audio buffers.");
        }

        public IAudioSource CreateSource(IAudioBuffer buffer)
        {
            throw new NotSupportedException(
                "FakeAudioManager does not create audio sources.");
        }

        public IAudioSource Play(IAudioBuffer buffer)
        {
            throw new NotSupportedException(
                "FakeAudioManager does not play audio.");
        }

        public void Dispose()
        {
            DisposeCount++;
        }
    }

    private sealed class FakeGraphicsDevice :
        IGraphicsDevice
    {
        public IRenderGraphExtensionRegistry RenderGraphExtensions => new RenderGraphExtensionRegistry();
        public RenderPipeline Pipeline => throw new NotSupportedException();
        public IFontManager Fonts =>
    throw new NotSupportedException();
        public IRenderTargetManager RenderTargets => throw new NotSupportedException();
        public IGraphicsBufferManager Buffers => throw new NotSupportedException();
        public IShaderManager Shaders => throw new NotSupportedException();
        public ITextureManager Textures =>
            throw new NotSupportedException();

        public void BeginFrame()
        {
        }

        public void Submit(
            IRenderCommand command)
        {
        }

        public void EndFrame()
        {
        }

        public void Resize(int x, int y, int width, int height) { }
        public void Dispose() { }
    }

    private sealed class FakeInput :
        IInput
    {
        public void Update()
        {
        }

        public bool IsDown(
            InputAction action)
        {
            return false;
        }

        public bool IsPressed(
            InputAction action)
        {
            return false;
        }

        public bool IsReleased(
            InputAction action)
        {
            return false;
        }

        public float GetValue(
            InputAction action)
        {
            return 0.0f;
        }
    }

    private sealed class RuntimeTestScript : IEntityScript
    {
        public int UpdateCount { get; private set; }

        public int FixedUpdateCount { get; private set; }

        public int DetachCount { get; private set; }

        public void Update(
            ScriptContext context,
            TimeSnapshot time)
        {
            UpdateCount++;
        }

        public void FixedUpdate(
            ScriptContext context,
            SimulationTime time)
        {
            FixedUpdateCount++;
        }

        public void OnDetach(ScriptContext context)
        {
            DetachCount++;
        }
    }

    private sealed class FakeGameLoopController :
        IGameLoopController
    {
        public bool IsPaused { get; private set; }

        public int StepCount { get; private set; }

        public void Pause()
        {
            IsPaused = true;
        }

        public void Resume()
        {
            IsPaused = false;
        }

        public bool RequestStep()
        {
            if (!IsPaused)
            {
                return false;
            }

            StepCount++;

            return true;
        }
    }
}