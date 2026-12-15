
using Engine.Core.Math;
using Engine.Core.Systems;
using Engine.Core.Time;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Hosting.Server;
using Engine.Physics.Components;
using Engine.Runtime;
using Engine.Scripting;

namespace Engine.Tests.Runtime;

public sealed class DedicatedServerGameIntegrationTests
{

    [Fact]
    public async Task RunAsync_ExecutesPhysicsAndScripts_InHeadlessRuntime()
    {
        using var cancellation = new CancellationTokenSource();

        ServerPhysicsIntegrationGame? game = null;

        await DedicatedServerHost.RunAsync(
            runtime =>
            {
                game = new ServerPhysicsIntegrationGame(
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

        Assert.True(game.PhysicsAvailable);

        // Физика действительно переместила сущность.
        Assert.True(game.FinalPositionX > Fixed32.Zero);

        // Пользовательская FixedUpdate-система выполнялась.
        Assert.True(game.SystemFixedUpdateCount > 0);

        // ScriptRuntime выполнил оба цикла обновления.
        Assert.True(game.Script.AttachCount > 0);
        Assert.True(game.Script.UpdateCount > 0);
        Assert.True(game.Script.FixedUpdateCount > 0);

        // Runtime.Dispose() вызвал OnDetach скрипта.
        Assert.Equal(1, game.Script.DetachCount);

        Assert.False(game.HasGraphics);
        Assert.False(game.HasInput);
        Assert.False(game.HasCamera);
        Assert.False(game.HasAudio);

        Assert.Equal(0, game.RenderCount);
    }

    private struct ServerPhysicsProbeComponent
    {
        public int FixedUpdateCount;
    }

    private sealed class ServerPhysicsProbeSystem : IFixedUpdateSystem
    {
        private readonly Engine.ECS.World _world;
        private readonly EntityId _entity;
        private readonly CancellationTokenSource _cancellation;

        public ServerPhysicsProbeSystem(
            Engine.ECS.World world,
            EntityId entity,
            CancellationTokenSource cancellation)
        {
            _world = world;
            _entity = entity;
            _cancellation = cancellation;
        }

        public void FixedUpdate(FixedSystemContext context)
        {
            _world.Get<ServerPhysicsProbeComponent>(_entity)
                .FixedUpdateCount++;

            _cancellation.Cancel();
        }
    }

    private sealed class ServerPhysicsProbeScript : IEntityScript
    {
        public int AttachCount { get; private set; }
        public int UpdateCount { get; private set; }
        public int FixedUpdateCount { get; private set; }
        public int DetachCount { get; private set; }

        public void OnAttach(ScriptContext context)
        {
            AttachCount++;
        }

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

    private sealed class ServerPhysicsIntegrationGame : EngineGame
    {
        private readonly CancellationTokenSource _cancellation;
        private EntityId _entity;

        public ServerPhysicsProbeScript Script { get; } = new();

        public bool PhysicsAvailable { get; private set; }

        public bool HasGraphics { get; private set; }
        public bool HasInput { get; private set; }
        public bool HasCamera { get; private set; }
        public bool HasAudio { get; private set; }

        public Fixed32 FinalPositionX { get; private set; }

        public int SystemFixedUpdateCount { get; private set; }
        public int RenderCount { get; private set; }

        public ServerPhysicsIntegrationGame(
            EngineRuntime runtime,
            CancellationTokenSource cancellation)
            : base(runtime)
        {
            _cancellation = cancellation;
        }

        protected override void ConfigureRuntime()
        {
            _entity = Runtime.EcsWorld.CreateEntity();

            Runtime.EcsWorld.Add(
                _entity,
                new WorldTransform2D(FixedVector2.Zero));

            var body = PhysicsBody2D.Dynamic(Fixed32.One);

            body.GravityScale = Fixed32.Zero;
            body.Velocity = new FixedVector2(
                Fixed32.One,
                Fixed32.Zero);

            Runtime.EcsWorld.Add(_entity, body);
            Runtime.EcsWorld.Add(
                _entity,
                new ServerPhysicsProbeComponent());

            Runtime.ScriptRegistry.Register(
                "server.physics-probe",
                () => Script);

            Runtime.Scheduler.Add(
                new ServerPhysicsProbeSystem(
                    Runtime.EcsWorld,
                    _entity,
                    _cancellation),
                SystemPhase.FixedUpdate);
        }

        protected override void OnInitialize()
        {
            PhysicsAvailable = Runtime.Physics is not null;

            HasGraphics = Runtime.Services.HasGraphics;
            HasInput = Runtime.Services.HasInput;
            HasCamera = Runtime.Services.HasCamera;
            HasAudio = Runtime.Services.HasAudio;

            Runtime.Scripts.Attach(
                _entity,
                "server.physics-probe");
        }

        protected override void OnShutdown()
        {
            FinalPositionX = Runtime.EcsWorld
                .Get<WorldTransform2D>(_entity)
                .Position.X;

            SystemFixedUpdateCount = Runtime.EcsWorld
                .Get<ServerPhysicsProbeComponent>(_entity)
                .FixedUpdateCount;
        }

        protected override void OnRender(double interpolationAlpha)
        {
            RenderCount++;
        }
    }


    [Fact]
    public async Task RunAsync_RunsHeadlessEngineGame_WithEcsAndFixedUpdateSystem()
    {
        using var cancellation = new CancellationTokenSource();

        ServerIntegrationGame? game = null;

        await DedicatedServerHost.RunAsync(
            runtime =>
            {
                game = new ServerIntegrationGame(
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

        Assert.False(game.HasGraphics);
        Assert.False(game.HasInput);
        Assert.False(game.HasCamera);
        Assert.False(game.HasAudio);

        Assert.True(game.PhysicsAvailable);
        Assert.True(game.EntityCreated);
        Assert.True(game.FinalFixedUpdateCount > 0);
        Assert.Equal(1, game.ShutdownCount);
        Assert.Equal(0, game.RenderCount);
    }

    private struct ServerProbeComponent
    {
        public int FixedUpdateCount;
    }

    private sealed class ServerProbeFixedSystem : IFixedUpdateSystem
    {
        private readonly Engine.ECS.World _world;
        private readonly EntityId _entity;
        private readonly CancellationTokenSource _cancellation;

        public ServerProbeFixedSystem(
            Engine.ECS.World world,
            EntityId entity,
            CancellationTokenSource cancellation)
        {
            _world = world;
            _entity = entity;
            _cancellation = cancellation;
        }

        public void FixedUpdate(FixedSystemContext context)
        {
            _world.Get<ServerProbeComponent>(_entity)
                .FixedUpdateCount++;

            _cancellation.Cancel();
        }
    }

    private sealed class ServerIntegrationGame : EngineGame
    {
        private readonly CancellationTokenSource _cancellation;
        private EntityId _entity;

        public bool HasGraphics { get; private set; }
        public bool HasInput { get; private set; }
        public bool HasCamera { get; private set; }
        public bool HasAudio { get; private set; }

        public bool PhysicsAvailable { get; private set; }
        public bool EntityCreated { get; private set; }

        public int FinalFixedUpdateCount { get; private set; }
        public int ShutdownCount { get; private set; }
        public int RenderCount { get; private set; }

        public ServerIntegrationGame(
            EngineRuntime runtime,
            CancellationTokenSource cancellation)
            : base(runtime)
        {
            _cancellation = cancellation;
        }

        protected override void ConfigureRuntime()
        {
            _entity = Runtime.EcsWorld.CreateEntity();

            Runtime.EcsWorld.Add(
                _entity,
                new ServerProbeComponent());

            Runtime.Scheduler.Add(
                new ServerProbeFixedSystem(
                    Runtime.EcsWorld,
                    _entity,
                    _cancellation),
                SystemPhase.FixedUpdate);
        }

        protected override void OnInitialize()
        {
            HasGraphics = Runtime.Services.HasGraphics;
            HasInput = Runtime.Services.HasInput;
            HasCamera = Runtime.Services.HasCamera;
            HasAudio = Runtime.Services.HasAudio;

            PhysicsAvailable = Runtime.Physics is not null;
            EntityCreated = Runtime.EcsWorld.Exists(_entity);
        }

        protected override void OnRender(double interpolationAlpha)
        {
            RenderCount++;
        }

        protected override void OnShutdown()
        {
            FinalFixedUpdateCount =
                Runtime.EcsWorld
                    .Get<ServerProbeComponent>(_entity)
                    .FixedUpdateCount;

            ShutdownCount++;
        }
    }
}
