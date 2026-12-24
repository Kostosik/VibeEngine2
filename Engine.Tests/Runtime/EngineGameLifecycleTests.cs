using Engine.Core.Events;
using Engine.Core.Math;
using Engine.Core.Systems;
using Engine.Core.Time;
using Engine.ECS.Entities;
using Engine.Runtime;

namespace Engine.Tests.Runtime;

public sealed class EngineGameLifecycleTests
{
    [Fact]
    public void HeadlessGame_UpdatesWithoutInputAndSkipsRender()
    {
        using var runtime = CreateRuntime();
        var game = new HeadlessExecutionProbeGame(runtime);

        game.Initialize();

        game.Update(default);
        game.FixedUpdate(CreateSimulationTime(1));
        game.Render(0.0);

        Assert.Equal(1, game.UpdateCount);
        Assert.Equal(1, game.FixedUpdateCount);
        Assert.Equal(0, game.RenderCount);

        game.Shutdown();
    }

    [Fact]
    public void Shutdown_WhenOnShutdownThrowsStillShutsDownRuntime()
    {
        using var runtime = CreateRuntime();

        var originalException =
            new InvalidOperationException("Game shutdown failed.");

        var game = new ShutdownFailureProbeGame(
            runtime,
            originalException);

        game.Initialize();

        var exception = Assert.Throws<InvalidOperationException>(
            () => game.Shutdown());

        Assert.Same(originalException, exception);
        Assert.True(runtime.IsShutdown);
        Assert.Equal(1, game.ShutdownCount);

        // Ошибка пользовательской очистки не должна
        // позволять продолжить выполнение игры.
        Assert.Throws<InvalidOperationException>(
            () => game.Update(default));

        // Повторная остановка не запускает очистку снова.
        game.Shutdown();

        Assert.Equal(1, game.ShutdownCount);
    }

    private sealed class ShutdownFailureProbeGame : EngineGame
    {
        private readonly Exception _exception;

        public int ShutdownCount { get; private set; }

        public ShutdownFailureProbeGame(
            EngineRuntime runtime,
            Exception exception)
            : base(runtime)
        {
            _exception = exception;
        }

        protected override void OnShutdown()
        {
            ShutdownCount++;
            throw _exception;
        }
    }

    [Fact]
    public void Initialize_WhenConfigureRuntimeThrows_CleansUpAndPreservesOriginalException()
    {
        using var runtime = CreateRuntime();

        var originalException =
            new InvalidOperationException("ConfigureRuntime failed.");

        var game = new InitializationFailureProbeGame(
            runtime,
            failDuringConfigure: true,
            originalException);

        var exception = Assert.Throws<InvalidOperationException>(
            () => game.Initialize());

        Assert.Same(originalException, exception);
        Assert.Equal(1, game.ShutdownCount);
        Assert.False(runtime.IsInitialized);

        // Повторный Shutdown не вызывает очистку повторно.
        game.Shutdown();

        Assert.Equal(1, game.ShutdownCount);
    }

    [Fact]
    public void Initialize_WhenOnInitializeThrows_CleansUpAndPreservesOriginalException()
    {
        using var runtime = CreateRuntime();

        var originalException =
            new InvalidOperationException("OnInitialize failed.");

        var game = new InitializationFailureProbeGame(
            runtime,
            failDuringConfigure: false,
            originalException);

        var exception = Assert.Throws<InvalidOperationException>(
            () => game.Initialize());

        Assert.Same(originalException, exception);
        Assert.Equal(1, game.ShutdownCount);
        Assert.True(runtime.IsInitialized);
        Assert.True(runtime.IsShutdown);

        game.Shutdown();

        Assert.Equal(1, game.ShutdownCount);
    }

    [Fact]
    public void Shutdown_IsIdempotent_AndRejectsFurtherGameLoopCalls()
    {
        using var runtime = CreateRuntime();
        var game = new LifecycleProbeGame(runtime);

        game.Initialize();

        game.FixedUpdate(CreateSimulationTime(1));

        Assert.Equal(
            1,
            runtime.EcsWorld
                .Get<ProbeComponent>(game.Entity)
                .ExecutionCount);

        game.Shutdown();

        Assert.True(runtime.IsShutdown);
        Assert.Equal(1, game.ShutdownCount);

        Assert.Throws<InvalidOperationException>(
            () => game.Update(default));

        Assert.Throws<InvalidOperationException>(
            () => game.FixedUpdate(CreateSimulationTime(2)));

        Assert.Throws<InvalidOperationException>(
            () => game.Render(0.0));

        // Повторная остановка не должна повторять очистку игры.
        game.Shutdown();

        Assert.Equal(1, game.ShutdownCount);
    }


    [Fact]
    public void Shutdown_DisposesGameOwnedEventSubscription()
    {
        using var runtime = CreateRuntime();
        var game = new SubscriptionProbeGame(runtime);

        game.Initialize();

        runtime.Events.Publish(new LifecycleProbeEvent());
        runtime.Events.DispatchPending();

        Assert.Equal(1, game.ReceivedCount);

        game.Shutdown();

        // После остановки подписчик больше не должен получать события.
        runtime.Events.Publish(new LifecycleProbeEvent());
        runtime.Events.DispatchPending();

        Assert.Equal(1, game.ReceivedCount);
    }

    private sealed record LifecycleProbeEvent : IEvent;

    private sealed class SubscriptionProbeGame : EngineGame
    {
        private EventSubscription? _subscription;

        public int ReceivedCount { get; private set; }

        public SubscriptionProbeGame(EngineRuntime runtime)
            : base(runtime)
        {
        }

        protected override void ConfigureRuntime()
        {
            _subscription = Runtime.Events.Subscribe<LifecycleProbeEvent>(
                _ => ReceivedCount++);
        }

        protected override void OnShutdown()
        {
            _subscription?.Dispose();
            _subscription = null;
        }
    }

    [Fact]
    public void FixedUpdate_InvokesHooksAroundSimulationStep()
    {
        using var runtime = CreateRuntime();
        var game = new LifecycleProbeGame(runtime);

        game.Initialize();

        var firstTime = CreateSimulationTime(1);

        game.FixedUpdate(firstTime);

        Assert.Equal(0, game.BeforeFixedExecutionCount);
        Assert.Equal(1, game.AfterFixedExecutionCount);
        Assert.Equal(1, game.AfterFixedUpdateCount);
        Assert.Equal(firstTime, game.LastCompletedSimulationTime);

        var secondTime = CreateSimulationTime(2);

        game.FixedUpdate(secondTime);

        Assert.Equal(1, game.BeforeFixedExecutionCount);
        Assert.Equal(2, game.AfterFixedExecutionCount);
        Assert.Equal(2, game.AfterFixedUpdateCount);
        Assert.Equal(secondTime, game.LastCompletedSimulationTime);

        game.Shutdown();
    }

    [Fact]
    public void NewRuntime_DoesNotInheritEntitiesOrUserSystemRegistrations()
    {
        using var firstRuntime = CreateRuntime();

        var initialSystemCount =
            firstRuntime.Scheduler.SystemCount;

        var firstGame =
            new LifecycleProbeGame(firstRuntime);

        firstGame.Initialize();

        var previousEntity = firstGame.Entity;

        Assert.Equal(
            initialSystemCount + 1,
            firstRuntime.Scheduler.SystemCount);

        firstGame.FixedUpdate(CreateSimulationTime(1));

        Assert.Equal(
            1,
            firstRuntime.EcsWorld
                .Get<ProbeComponent>(previousEntity)
                .ExecutionCount);

        firstGame.Shutdown();
        firstRuntime.Dispose();

        // Новый экземпляр должен иметь собственное состояние.
        using var secondRuntime = CreateRuntime();

        Assert.Equal(
            0,
            secondRuntime.EcsWorld.EntityCount);

        Assert.False(
            secondRuntime.EcsWorld.Exists(previousEntity));

        Assert.Equal(
            initialSystemCount,
            secondRuntime.Scheduler.SystemCount);

        var secondGame =
            new LifecycleProbeGame(secondRuntime);

        secondGame.Initialize();

        Assert.Equal(
            initialSystemCount + 1,
            secondRuntime.Scheduler.SystemCount);

        secondGame.FixedUpdate(CreateSimulationTime(1));

        Assert.Equal(
            1,
            secondRuntime.EcsWorld
                .Get<ProbeComponent>(secondGame.Entity)
                .ExecutionCount);

        secondGame.Shutdown();
    }

    private static EngineRuntime CreateRuntime()
    {
        return new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });
    }

    private static SimulationTime CreateSimulationTime(int tick)
    {
        return new SimulationTime(
            Fixed32.FromRatio(1, 20),
            new Tick((ulong)tick));
    }

    private struct ProbeComponent
    {
        public int ExecutionCount { get; set; }
    }

    private sealed class ProbeFixedSystem : IFixedUpdateSystem
    {
        private readonly Engine.ECS.World _world;
        private readonly EntityId _entity;

        public ProbeFixedSystem(
            Engine.ECS.World world,
            EntityId entity)
        {
            _world = world;
            _entity = entity;
        }

        public void FixedUpdate(FixedSystemContext context)
        {
            ref var component =
                ref _world.Get<ProbeComponent>(_entity);

            component.ExecutionCount++;
        }
    }

    private sealed class LifecycleProbeGame : EngineGame
    {
        public EntityId Entity { get; private set; }

        public int ShutdownCount { get; private set; }

        public int BeforeFixedExecutionCount { get; private set; }

        public int AfterFixedExecutionCount { get; private set; }

        public int AfterFixedUpdateCount { get; private set; }

        public SimulationTime LastCompletedSimulationTime
        {
            get;
            private set;
        }

        public LifecycleProbeGame(EngineRuntime runtime)
            : base(runtime)
        {
        }

        protected override void ConfigureRuntime()
        {
            Entity = Runtime.EcsWorld.CreateEntity();

            Runtime.EcsWorld.Add(
                Entity,
                new ProbeComponent());

            Runtime.Scheduler.Add(
                new ProbeFixedSystem(
                    Runtime.EcsWorld,
                    Entity),
                SystemPhase.FixedUpdate);
        }

        protected override void OnFixedUpdate(SimulationTime time)
        {
            BeforeFixedExecutionCount =
                Runtime.EcsWorld
                    .Get<ProbeComponent>(Entity)
                    .ExecutionCount;
        }

        protected override void OnAfterFixedUpdate(SimulationTime time)
        {
            AfterFixedExecutionCount =
                Runtime.EcsWorld
                    .Get<ProbeComponent>(Entity)
                    .ExecutionCount;

            AfterFixedUpdateCount++;
            LastCompletedSimulationTime = time;
        }

        protected override void OnShutdown()
        {
            ShutdownCount++;
        }
    }

    private sealed class HeadlessExecutionProbeGame : EngineGame
    {
        public int UpdateCount { get; private set; }

        public int FixedUpdateCount { get; private set; }

        public int RenderCount { get; private set; }

        public HeadlessExecutionProbeGame(EngineRuntime runtime)
            : base(runtime)
        {
        }

        protected override void OnUpdate(TimeSnapshot time)
        {
            UpdateCount++;
        }

        protected override void OnFixedUpdate(SimulationTime time)
        {
            FixedUpdateCount++;
        }

        protected override void OnRender(double interpolationAlpha)
        {
            RenderCount++;
        }
    }

    private sealed class InitializationFailureProbeGame : EngineGame
    {
        private readonly bool _failDuringConfigure;
        private readonly Exception _originalException;

        public int ShutdownCount { get; private set; }

        public InitializationFailureProbeGame(
            EngineRuntime runtime,
            bool failDuringConfigure,
            Exception originalException)
            : base(runtime)
        {
            _failDuringConfigure = failDuringConfigure;
            _originalException = originalException;
        }

        protected override void ConfigureRuntime()
        {
            if (_failDuringConfigure)
            {
                throw _originalException;
            }
        }

        protected override void OnInitialize()
        {
            if (!_failDuringConfigure)
            {
                throw _originalException;
            }
        }

        protected override void OnShutdown()
        {
            ShutdownCount++;

            // Проверяем, что ошибка очистки не подменяет
            // первоначальную ошибку инициализации.
            throw new InvalidOperationException("Cleanup failed.");
        }
    }
}
