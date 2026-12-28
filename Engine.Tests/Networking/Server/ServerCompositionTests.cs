using Engine.Core.Commands;
using Engine.Core.Math;
using Engine.Core.Replays;
using Engine.Core.Time;
using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Hosting.Server;
using Engine.Networking.Composition.Server;
using Engine.Networking.Connections;
using Engine.Networking.GameSessions.Commands;
using Engine.Networking.Composition.Client;
using Engine.Networking.GameSessions.Participants;
using Engine.Networking.GameSessions.Sessions;
using Engine.Networking.Protocol;
using Engine.Networking.Replication;
using Engine.Networking.Sessions;
using Engine.Networking.Simulation;
using Engine.Networking.Topology;
using Engine.Networking.Transport;
using Engine.Runtime;
using Engine.Serialization.Binary;
using Engine.Serialization.Types;

namespace Engine.Tests.Networking.Server;

public sealed class ServerCompositionTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(
            1,
            new Guid("1d743f6c-ef24-44d8-89c4-9e629c26b202"),
            1);

    [Fact]
    public void ServerComposition_AdmitsCompatibleClient()
    {
        var endpoint = new NetworkListenEndpoint(
            "server-composition",
            28301);

        using var runtime = new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        using var server = CreateServer(
            runtime.EcsWorld,
            runtime.Commands,
            new ReplayCommandRegistry(),
            endpoint,
            RejectCommand);

        using var client = new NetworkSession(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Client,
                Identity));

        server.Start(endpoint);

        client.Start(
            new NetworkListenEndpoint(
                "server-composition-client",
                28302));

        client.Connect(
            new NetworkEndpoint(
                endpoint.Host,
                endpoint.Port));

        for (var i = 0; i < 10; i++)
        {
            client.Update();
            server.Update();
        }

        var serverPeer =
            Assert.Single(server.Protocol.Peers);

        var clientPeer =
            Assert.Single(client.Protocol!.Peers);

        Assert.True(serverPeer.ClientId.IsValid);

        Assert.Equal(
            serverPeer.ClientId,
            clientPeer.ClientId);

        Assert.Null(server.LocalParticipant);

        Assert.Equal(
            1,
            server.Membership.BoundClientCount);
    }

    [Fact]
    public async Task DedicatedHost_RunsAuthoritativeServerComposition()
    {
        var endpoint = new NetworkListenEndpoint(
            "dedicated-server-composition",
            28307);

        using var cancellation =
            new CancellationTokenSource(
                TimeSpan.FromSeconds(10));

        var registry = new ReplayCommandRegistry();

        registry.Register<AddValueCommand>(
            "add_value");

        ServerProbeGame? game = null;

        await DedicatedServerHost.RunAsync(
            runtime =>
            {
                game = new ServerProbeGame(
                    runtime,
                    registry,
                    endpoint,
                    stepCompleted: current =>
                    {
                        if (current.CompletedStepCount == 1)
                        {
                            current.SubmitLocalCommand(
                                new AddValueCommand(25));
                        }

                        if (current.CompletedStepCount >= 2)
                        {
                            cancellation.Cancel();
                        }
                    });

                return game;
            },
            new DedicatedServerHostOptions
            {
                UpdateInterval =
                    TimeSpan.FromMilliseconds(1)
            },
            cancellation.Token);

        Assert.NotNull(game);

        Assert.False(game.HasGraphics);
        Assert.False(game.HasInput);
        Assert.False(game.HasAudio);
        Assert.False(game.HasCamera);

        Assert.True(game.CompletedStepCount >= 2);

        Assert.Equal(25, game.Value);
        Assert.Equal(25, game.CompletedValue);

        Assert.Equal(1, game.ShutdownCount);
    }

    [Fact]
    public void Initialize_WhenServerStartFails_CleansUpComposition()
    {
        var endpoint = new NetworkListenEndpoint(
            "server-composition-failed-start",
            28309);

        using var occupiedSession = new NetworkSession(
            new LoopbackTransport());

        occupiedSession.Start(endpoint);

        var registry = new ReplayCommandRegistry();

        registry.Register<AddValueCommand>(
            "add_value");

        using var runtime = new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        var game = new ServerProbeGame(
            runtime,
            registry,
            endpoint);

        using var server = game.Server;

        Assert.Throws<InvalidOperationException>(
            () => game.Initialize());

        Assert.Equal(1, game.ShutdownCount);

        Assert.True(runtime.IsShutdown);

        Assert.Throws<ObjectDisposedException>(
            () => server.Update());

        game.Shutdown();

        Assert.Equal(1, game.ShutdownCount);
    }

    [Fact]
    public void Dispose_ReleasesEndpoint_AndIsIdempotent()
    {
        var endpoint = new NetworkListenEndpoint(
            "server-composition-dispose",
            28308);

        using var runtime = new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        using var server = CreateServer(
            runtime.EcsWorld,
            runtime.Commands,
            new ReplayCommandRegistry(),
            endpoint,
            RejectCommand);

        server.Start(endpoint);

        server.Dispose();
        server.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () => server.Update());

        using var replacement = CreateServer(
            runtime.EcsWorld,
            runtime.Commands,
            new ReplayCommandRegistry(),
            endpoint,
            RejectCommand);

        replacement.Start(endpoint);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Replication_PublishesCompletedSimulationState(
    bool approve)
    {
        var serverEndpoint = new NetworkEndpoint(
            "server-replication",
            28305);

        var clientEndpoint = new NetworkEndpoint(
            "server-replication-client",
            28306);

        var commandRegistry =
            new ReplayCommandRegistry();

        commandRegistry.Register<AddValueCommand>(
            "add_value");

        var registry =
            new ReplicatedComponentRegistry();

        registry.Register(
            "engine.transform2d",
            new WorldTransform2DSerializer());

        using var runtime = new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        using var client = new NetworkSession(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Client,
                Identity));

        using var clientWorld = new World();

        var clientMap = new NetworkEntityMap(
            clientWorld);

        var clientStateService =
            new ReplicationStateService(registry);

        using var clientReplication =
            new ClientReplicationService(
                clientWorld,
                clientMap,
                new ReplicationEntityService(
                    clientStateService),
                SerializationContext.Default);

        using var clientChannel =
            new ClientReplicationChannel(
                client,
                clientReplication);

        client.ApplicationConnectionReady += connection =>
        {
            Assert.True(
                clientChannel.TryBindAuthority(
                    connection.Id));
        };

        var game = new ServerProbeGame(
            runtime,
            commandRegistry,
            new NetworkListenEndpoint(
                serverEndpoint.Host,
                serverEndpoint.Port),
            replicationRegistry: registry,
            admissionPolicy: _ => approve);

        using var server = game.Server;

        game.Initialize();

        client.Start(clientEndpoint);
        client.Connect(serverEndpoint);

        void Pump(int iterations = 1)
        {
            for (var i = 0; i < iterations; i++)
            {
                client.Update();
                clientChannel.Update();

                game.Update(default);
            }
        }

        Pump(10);

        if (!approve)
        {
            Assert.False(
                clientMap.TryGetEntity(
                    new NetworkEntityId(100),
                    out _));

            Assert.Equal(
                0,
                server.Membership!.BoundClientCount);

            Assert.Equal(
                0,
                server.ReplicationPeerCount);

            Assert.False(clientReplication.IsReady);

            game.Shutdown();

            return;
        }

        Assert.True(clientReplication.IsReady);

        var peer = Assert.Single(
            server.Protocol.Peers);

        Assert.True(
            server.TryGetReplicationPeerState(
                peer.ConnectionId,
                out var peerState));

        Assert.Equal(
            ServerReplicationPeerState.Ready,
            peerState);

        Assert.True(
            clientMap.TryGetEntity(
                new NetworkEntityId(100),
                out var clientEntity));

        Assert.Equal(
            FixedVector2.Zero,
            clientWorld.Get<WorldTransform2D>(
                clientEntity).Position);

        game.SubmitLocalCommand(
            new AddValueCommand(10));

        Pump();

        // Variable Update does not execute commands.
        Assert.Equal(0, game.Value);

        game.FixedUpdate(
            new SimulationTime(
                Fixed32.FromRatio(1, 20),
                new Tick(1)));

        Pump();

        Assert.Equal(10, game.CompletedValue);

        // Tick 1 is not a publication tick.
        Assert.Equal(
            FixedVector2.Zero,
            clientWorld.Get<WorldTransform2D>(
                clientEntity).Position);

        game.SubmitLocalCommand(
            new AddValueCommand(20));

        game.FixedUpdate(
            new SimulationTime(
                Fixed32.FromRatio(1, 20),
                new Tick(2)));

        Assert.Equal(30, game.CompletedValue);

        // Capturing a frame does not send it.
        Assert.Equal(
            FixedVector2.Zero,
            clientWorld.Get<WorldTransform2D>(
                clientEntity).Position);

        game.Update(default);

        client.Update();

        // Receiving packets does not mutate the World.
        Assert.True(
            clientReplication.PendingPackets > 0);

        Assert.Equal(
            FixedVector2.Zero,
            clientWorld.Get<WorldTransform2D>(
                clientEntity).Position);

        clientChannel.Update();

        Assert.Equal(
            runtime.EcsWorld.Get<WorldTransform2D>(
                game.ReplicatedEntity).Position,
            clientWorld.Get<WorldTransform2D>(
                clientEntity).Position);

        Assert.Equal(
            Fixed32.FromRatio(30, 1),
            clientWorld.Get<WorldTransform2D>(
                clientEntity).Position.X);

        Assert.Equal(
            new Tick(2),
            clientReplication.LastServerTick);

        // A replacement binding must not inherit
        // the previous replication stream.
        var membership = server.Membership!;

        Assert.True(
            membership.TryGetParticipantByClient(
                peer.ClientId,
                out var previous));

        var previousVersion =
            previous!.BindingVersion;

        Assert.True(
            membership.RemoveParticipant(
                previous.Id));

        var replacement =
            membership.AddRemoteParticipant(
                peer.ClientId);

        Assert.NotEqual(
            previousVersion,
            replacement.BindingVersion);

        Pump(10);

        Assert.Equal(
            0,
            server.ReplicationPeerCount);

        Assert.Equal(
            ClientReplicationState.Disconnected,
            clientReplication.State);

        Assert.False(
            clientChannel.AuthorityConnection.IsValid);

        Assert.Equal(
            0,
            clientReplication.ReplicaCount);

        Assert.Equal(0, clientMap.Count);

        game.Shutdown();
    }
    [Fact]
    public void FixedUpdate_ProcessesLocalAndRemoteCommands()
    {
        var endpoint = new NetworkListenEndpoint(
            "server-simulation",
            28303);

        var registry = new ReplayCommandRegistry();

        registry.Register<AddValueCommand>(
            "add_value");

        using var runtime = new EngineRuntime(
            new EngineRuntimeOptions
            {
                ToolingEnabled = false
            });

        var replicationRegistry =
            new ReplicatedComponentRegistry();

        replicationRegistry.Register(
            "engine.transform2d",
            new WorldTransform2DSerializer());

        using var clientWorld = new World();

        using var client = new ClientComposition(
            new LoopbackTransport(),
            clientWorld,
            registry,
            new ClientCompositionOptions
            {
                Protocol = new NetworkProtocolOptions(
                    NetworkProtocolRole.Client,
                    Identity),

                ReplicationRegistry = replicationRegistry,

                TickCoordinatorOptions =
                    new ClientTickCoordinatorOptions
                    {
                        InitialRoundTripTime = TimeSpan.Zero,
                        SafetyTicks = 1,
                        MaxSampleAge = TimeSpan.FromSeconds(10)
                    }
            });

        var game = new ServerProbeGame(
            runtime,
            registry,
            endpoint,
            replicationRegistry: replicationRegistry);

        using var server = game.Server;

        game.Initialize();

        Assert.Equal(
            ClientCompositionState.Stopped,
            client.State);

        client.Start(
            new NetworkListenEndpoint(
                "server-simulation-client",
                28304));

        Assert.Equal(
            ClientCompositionState.Disconnected,
            client.State);

        client.Connect(
            new NetworkEndpoint(
                endpoint.Host,
                endpoint.Port));

        Assert.Equal(
            ClientCompositionState.Connecting,
            client.State);

        Assert.False(client.CanSendCommands);

        Assert.False(
            client.TryGetTargetTick(out _));

        Assert.False(
            client.SendCommand(
                new AddValueCommand(100)));

        Assert.False(
            client.SendCommand(
                new Tick(1),
                new AddValueCommand(100)));

        for (var i = 0; i < 10; i++)
        {
            client.Update();

            game.Update(default);
        }

        var remotePeer =
            Assert.Single(server.Protocol.Peers);

        Assert.True(remotePeer.ClientId.IsValid);

        Assert.True(
            client.IsReady,
            $"Client state: {client.State}; " +
            $"Fault: {client.LastFault}; " +
            $"Connection failure: {client.LastConnectionFailure}; " +
            $"Pending packets: {client.PendingReplicationPackets}");

        Assert.Equal(
            ClientCompositionState.Ready,
            client.State);

        Assert.True(
            server.IsPeerReady(remotePeer.ConnectionId));

        Assert.True(client.CanSendCommands);

        Assert.True(
            client.TryEstimateServerTick(
                out var estimatedTick));

        Assert.True(
            estimatedTick.Value >= server.NextTick.Value);

        Assert.True(
            client.TryGetTargetTick(
                out var targetTick));

        Assert.True(
            targetTick.Value > estimatedTick.Value);

        Assert.Equal(1, client.ReplicaCount);

        Assert.True(
            client.TryGetEntity(
                new NetworkEntityId(100),
                out var replicaEntity));

        Assert.True(clientWorld.Exists(replicaEntity));

        var membership =
            Assert.IsType<GameSession>(server.Membership);

        Assert.True(
            membership.TryGetParticipantByClient(
                remotePeer.ClientId,
                out var remote));

        var local =
            Assert.IsType<GameSessionParticipant>(
                server.LocalParticipant);

        Assert.NotEqual(local.Id, remote!.Id);

        Assert.True(
            membership.IsOwner(
                local.Id,
                game.ReplicatedEntity));

        // Tick 1: local participant owns the entity.

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            game.SubmitLocalCommand(
                new AddValueCommand(10)));

        Assert.True(
            client.SendCommand(
                new Tick(1),
                new AddValueCommand(100)));

        game.Update(default);

        Assert.Equal(0, game.Value);
        Assert.Equal(0, game.CompletedValue);

        game.FixedUpdate(
            new SimulationTime(
                runtime.SimulationRate.SimulationDelta,
                new Tick(1)));

        // Remote command is unauthorized.

        Assert.Equal(10, game.Value);
        Assert.Equal(10, game.CompletedValue);

        // Transfer ownership to the remote participant.

        Assert.True(
            membership.TransferOwnership(
                game.ReplicatedEntity,
                remote.Id));

        Assert.False(
            membership.IsOwner(
                local.Id,
                game.ReplicatedEntity));

        // Automatically scheduled remote command.

        Assert.True(
            client.TryGetTargetTick(
                out var automaticTargetTick));

        Assert.True(
            automaticTargetTick.Value >=
                server.NextTick.Value);

        Assert.True(
            automaticTargetTick.Value -
                server.NextTick.Value <= 8);

        Assert.True(
            client.SendCommand(
                new AddValueCommand(5)));

        game.Update(default);

        // Receiving a command must not execute it immediately.

        Assert.Equal(10, game.Value);
        Assert.Equal(10, game.CompletedValue);

        // Advance through the admissible command window.

        var lastAutomaticTick =
            server.NextTick + 8UL;

        while (server.NextTick.Value <=
               lastAutomaticTick.Value)
        {
            game.FixedUpdate(
                new SimulationTime(
                    runtime.SimulationRate.SimulationDelta,
                    server.NextTick));
        }

        Assert.Equal(15, game.Value);
        Assert.Equal(15, game.CompletedValue);

        // Remote participant owns the entity.
        // Explicitly scheduled commands remain supported.

        var explicitTargetTick = server.NextTick;

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            game.SubmitLocalCommand(
                new AddValueCommand(100)));

        Assert.True(
            client.SendCommands(
                explicitTargetTick,
                new ICommand[]
                {
                new AddValueCommand(20),

                // Invalid game command value.
                new AddValueCommand(1000)
                }));

        game.Update(default);

        Assert.Equal(15, game.Value);

        game.FixedUpdate(
            new SimulationTime(
                runtime.SimulationRate.SimulationDelta,
                explicitTargetTick));

        // Local command and invalid remote command are rejected.

        Assert.Equal(35, game.Value);
        Assert.Equal(35, game.CompletedValue);

        // Send late input.

        Assert.True(
            client.SendCommand(
                explicitTargetTick,
                new AddValueCommand(100)));

        game.Update(default);

        // Simulation proceeds without valid input.

        game.FixedUpdate(
            new SimulationTime(
                runtime.SimulationRate.SimulationDelta,
                server.NextTick));

        Assert.Equal(35, game.Value);
        Assert.Equal(35, game.CompletedValue);

        var completedStepCount =
            game.CompletedStepCount;

        // Simulation proceeds without receiving any packets.

        game.FixedUpdate(
            new SimulationTime(
                runtime.SimulationRate.SimulationDelta,
                server.NextTick));

        Assert.Equal(35, game.Value);
        Assert.Equal(35, game.CompletedValue);

        Assert.Equal(
            completedStepCount + 1,
            game.CompletedStepCount);

        // ServerProbeGame publishes replication on even ticks.

        var lastPublishedTick = new Tick(
            (server.NextTick.Value - 1) & ~1UL);

        // Disconnect clears replication and timing state.

        client.Disconnect();

        Assert.False(client.IsReady);
        Assert.False(client.CanSendCommands);

        Assert.False(
            client.TryEstimateServerTick(out _));

        Assert.False(
            client.TryGetTargetTick(out _));

        Assert.False(
            client.SendCommand(
                new AddValueCommand(100)));

        Assert.False(
            client.SendCommand(
                server.NextTick,
                new AddValueCommand(100)));

        for (var i = 0; i < 10; i++)
        {
            client.Update();

            game.Update(default);
        }

        Assert.Equal(
            ClientCompositionState.Disconnected,
            client.State);

        Assert.False(client.CanSendCommands);

        Assert.False(
            client.TryEstimateServerTick(out _));

        Assert.False(
            client.TryGetTargetTick(out _));

        Assert.Equal(0, client.ReplicaCount);

        Assert.False(clientWorld.Exists(replicaEntity));

        Assert.Empty(server.Protocol.Peers);

        // Connect again using the same composition.

        client.Connect(
            new NetworkEndpoint(
                endpoint.Host,
                endpoint.Port));

        Assert.Equal(
            ClientCompositionState.Connecting,
            client.State);

        Assert.False(client.CanSendCommands);

        Assert.False(
            client.TryEstimateServerTick(out _));

        Assert.False(
            client.TryGetTargetTick(out _));

        Assert.False(
            client.SendCommand(
                new AddValueCommand(100)));

        for (var i = 0; i < 10; i++)
        {
            client.Update();

            game.Update(default);
        }

        Assert.True(client.IsReady);

        Assert.Equal(1, client.ReplicaCount);

        Assert.True(
            client.TryGetEntity(
                new NetworkEntityId(100),
                out var reconnectedEntity));

        Assert.True(
            clientWorld.Exists(reconnectedEntity));

        Assert.Equal(
            lastPublishedTick,
            client.LastServerTick);

        client.Dispose();

        Assert.Equal(
            ClientCompositionState.Disposed,
            client.State);

        Assert.Equal(0, client.ReplicaCount);

        Assert.False(
            clientWorld.Exists(reconnectedEntity));

        // Dispose must be idempotent.

        client.Dispose();

        game.Shutdown();
    }

    private sealed class ServerProbeGame : EngineGame
    {
        private readonly NetworkListenEndpoint? _listenEndpoint;

        private readonly Action<ServerProbeGame>?
            _stepCompleted;
        private readonly ServerComposition _server;
        public EntityId ReplicatedEntity { get; private set; }

        public bool ReplicationEnabled { get; set; }
        private CommandHandlerSubscription? _subscription;
        public ServerComposition Server => _server;
        public int Value { get; private set; }

        public int CompletedValue { get; private set; }
        public bool HasGraphics { get; private set; }

        public bool HasInput { get; private set; }

        public bool HasAudio { get; private set; }

        public bool HasCamera { get; private set; }

        public int ShutdownCount { get; private set; }

        public int CompletedStepCount { get; private set; }
        public ServerProbeGame(
            EngineRuntime runtime,
            ReplayCommandRegistry commandRegistry,
            NetworkListenEndpoint listenEndpoint,
            ReplicatedComponentRegistry? replicationRegistry = null,
            Func<NetworkPeer, bool>? admissionPolicy = null,
            Action<ServerProbeGame>? stepCompleted = null)
            : base(runtime)
        {
            _listenEndpoint = listenEndpoint;
            _stepCompleted = stepCompleted;

            _server = CreateServer(
                runtime.EcsWorld,
                runtime.Commands,
                commandRegistry,
                listenEndpoint,
                AuthorizeCommand,
                createLocalParticipant: true,
                replicationRegistry: replicationRegistry,
                admissionPolicy: admissionPolicy, simulationRate: runtime.SimulationRate);


            ReplicationEnabled = replicationRegistry is not null;
        }
        protected override void OnInitialize()
        {
            var membership = _server.Membership;

            var local = _server.LocalParticipant!;

            if (!membership.GrantOwnership(
                    local.Id,
                    ReplicatedEntity))
            {
                throw new InvalidOperationException(
                    "Failed to grant initial local ownership.");
            }

            HasGraphics = Runtime.Services.HasGraphics;
            HasInput = Runtime.Services.HasInput;
            HasAudio = Runtime.Services.HasAudio;
            HasCamera = Runtime.Services.HasCamera;

            _server.Start(_listenEndpoint);
        }

        private bool AuthorizeCommand(
    in CommandContext context,
    ICommand command)
        {
            if (command is not AddValueCommand addValue)
            {
                return false;
            }

            if (addValue.Value is < 1 or > 100)
            {
                return false;
            }

            return _server.Membership?.IsOwner(
                context.ParticipantId,
                ReplicatedEntity) == true;
        }

        protected override void ConfigureRuntime()
        {
            ReplicatedEntity = Runtime.EcsWorld.CreateEntity();

            Runtime.EcsWorld.Add(
                ReplicatedEntity,
                new NetworkIdentity(
                    new NetworkEntityId(100)));

            Runtime.EcsWorld.Add(
                ReplicatedEntity,
                new WorldTransform2D
                {
                    Position = FixedVector2.Zero
                });
            _subscription =
                Runtime.Simulation.CommandDispatcher.Register(
                    new AddValueCommandHandler(
                        value =>
                        {
                            Value += value;

                            Runtime.EcsWorld
                                .Get<WorldTransform2D>(
                                    ReplicatedEntity)
                                .Position = new FixedVector2(
                                    Fixed32.FromRatio(Value, 1),
                                    Fixed32.FromRatio(0, 1));
                        }));
        }

        public CommandSubmissionResult SubmitLocalCommand(
            ICommand command)
        {
            return _server.SubmitLocalCommand(command);
        }

        protected override void OnUpdate(TimeSnapshot time)
        {
            _server.Update();
        }

        protected override void OnFixedUpdate(
            SimulationTime time)
        {
            _server.ProcessCommands(time.Tick);
        }

        protected override void OnAfterFixedUpdate(
            SimulationTime time)
        {
            CompletedValue = Value;
            CompletedStepCount++;

            if (ReplicationEnabled &&
                time.Tick.Value % 2 == 0)
            {
                _server.PublishCompletedState(
                    time.Tick);
            }

            _stepCompleted?.Invoke(this);
        }

        protected override void OnShutdown()
        {
            ShutdownCount++;

            try
            {
                _server.Dispose();
            }
            finally
            {
                _subscription?.Dispose();
                _subscription = null;
            }
        }
    }
    private static ServerComposition CreateServer(
    World world,
    CommandQueue commands,
    ReplayCommandRegistry commandRegistry,
    NetworkListenEndpoint endpoint,
    CommandAuthorizationPolicy authorize,
    bool createLocalParticipant = false,
    ReplicatedComponentRegistry? replicationRegistry = null,
    Func<NetworkPeer, bool>? admissionPolicy = null, SimulationRate? simulationRate = null)
    {
        return new ServerComposition(
            new LoopbackTransport(),
            world,
            commands,
            commandRegistry,
            new ServerCompositionOptions
            {
                Protocol = new NetworkProtocolOptions(
                    NetworkProtocolRole.Server,
                    Identity),

                ServerNode = new NetworkNode(
                    new NetworkNodeId(1),
                    new NetworkEndpoint(
                        endpoint.Host,
                        endpoint.Port)),

                ReplicationRegistry =
                    replicationRegistry ??
                    new ReplicatedComponentRegistry(),

                AuthorizeCommand = authorize,

                AdmissionPolicy = admissionPolicy,

                CreateLocalParticipant = createLocalParticipant,
                SimulationRate =
                    simulationRate ?? new SimulationRate(20),
            });
    }

    private static bool RejectCommand(
        in CommandContext context,
        ICommand command)
    {
        return false;
    }
    private sealed record AddValueCommand(int Value)
    : ICommand;
    private sealed class AddValueCommandHandler
    : ICommandHandler<AddValueCommand>
    {
        private readonly Action<int> _apply;

        public AddValueCommandHandler(Action<int> apply)
        {
            _apply = apply;
        }

        public void Handle(AddValueCommand command)
        {
            _apply(command.Value);
        }
    }
}