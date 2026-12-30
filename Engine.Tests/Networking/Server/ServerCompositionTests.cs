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
using Engine.Networking.Packets;
using Engine.Networking.Replication;
using Engine.Networking.Sessions;
using Engine.Networking.Simulation;
using Engine.Networking.Topology;
using Engine.Networking.Transport;
using Engine.Runtime;
using Engine.Serialization.Binary;
using Engine.Serialization.Types;
using Engine.Tests.Application;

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
    public void ServerComposition_ReportsReplicationFaultAfterCleanup()
    {
        var endpoint = new NetworkListenEndpoint(
            "server-composition-replication-fault",
            28331);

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

        var faults = new List<ReplicationPeerFault>();
        var peerCountsAtNotification = new List<int>();
        var reentrantErrors = new List<Exception?>();

        server.PeerFaulted += fault =>
        {
            faults.Add(fault);
            peerCountsAtNotification.Add(server.ReplicationPeerCount);
            reentrantErrors.Add(Record.Exception(server.Update));
        };

        server.Start(endpoint);

        client.Start(
            new NetworkListenEndpoint(
                "server-composition-replication-fault-client",
                28332));

        var outbound = client.Connect(
            new NetworkEndpoint(endpoint.Host, endpoint.Port));

        for (var i = 0; i < 10; i++)
        {
            client.Update();
            server.Update();
        }

        var connectionId = Assert.Single(server.Protocol.Peers).ConnectionId;

        Assert.True(
            server.TryGetReplicationPeerState(connectionId, out var state));
        Assert.Equal(ServerReplicationPeerState.AwaitingConfirmation, state);

        var invalidConfirmation = new ReplicationEnvelopeSerializer()
            .Serialize(
                new ReplicationEnvelope(
                    ulong.MaxValue,
                    1,
                    new Tick(1),
                    ReplicationStreamOperation.SnapshotApplied));

        Assert.True(
            client.Send(
                outbound.Id,
                new NetworkPacket(
                    ReplicationStreamProtocol.EnvelopePacketId,
                    NetworkChannel.Reliable,
                    invalidConfirmation)));

        server.Update();

        Assert.Equal(
            new ReplicationPeerFault(
                connectionId,
                ReplicationPeerFaultReason.InvalidSnapshotConfirmation),
            Assert.Single(faults));
        Assert.Equal(0, Assert.Single(peerCountsAtNotification));
        Assert.IsType<InvalidOperationException>(Assert.Single(reentrantErrors));
        Assert.False(server.TryGetReplicationPeerState(connectionId, out _));
        Assert.False(server.IsPeerReady(connectionId));

        server.Update();

        Assert.Single(faults);
        var metrics = server.GetReplicationMetrics();
        Assert.Equal(1UL, metrics.InvalidSnapshotConfirmationCount);
        Assert.Equal(0, metrics.ActiveInitialSyncCount);
        Assert.Equal(0, metrics.ActivePublicationCount);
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

        var serverClock = new TestClock();
        var clientClock = new TestClock();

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
                        SafetyTicks = 1
                    }
            },
            clientClock);

        var game = new ServerProbeGame(
            runtime,
            registry,
            endpoint,
            replicationRegistry: replicationRegistry,
            tickClock: serverClock);

        using var server = game.Server;

        // Test helpers.

        void Pump()
        {
            for (var i = 0; i < 10; i++)
            {
                client.Update();
                game.Update(default);
            }
        }

        void Step()
        {
            game.FixedUpdate(
                new SimulationTime(
                    runtime.SimulationRate.SimulationDelta,
                    server.NextTick));
        }

        void Connect()
        {
            client.Connect(
                new NetworkEndpoint(
                    endpoint.Host,
                    endpoint.Port));
        }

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

        // Initial connection.

        Connect();

        Assert.Equal(
            ClientCompositionState.Connecting,
            client.State);

        Assert.False(client.CanSendCommands);
        Assert.False(client.TryGetTargetTick(out _));

        Assert.False(
            client.SendCommand(
                new AddValueCommand(100)));

        Assert.False(
            client.SendCommand(
                new Tick(1),
                new AddValueCommand(100)));

        Pump();

        var remotePeer =
            Assert.Single(server.Protocol.Peers);

        Assert.True(remotePeer.ClientId.IsValid);

        Assert.True(
            client.IsReady,
            $"Client state: {client.State}; " +
            $"Fault: {client.LastFault}; " +
            $"Connection failure: {client.LastConnectionFailure}");

        Assert.Equal(
            ClientCompositionState.Ready,
            client.State);

        Assert.True(
            server.IsPeerReady(remotePeer.ConnectionId));

        Assert.True(client.CanSendCommands);

        Assert.True(
            client.TryEstimateServerTick(
                out var estimatedTick));

        Assert.Equal(
            server.NextTick,
            estimatedTick);

        Assert.True(
            client.TryGetTargetTick(
                out var targetTick));

        Assert.Equal(
            server.NextTick + 1UL,
            targetTick);

        // Initial replication.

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

        Step();

        // Unauthorized remote command is rejected.

        Assert.Equal(10, game.Value);
        Assert.Equal(10, game.CompletedValue);

        // Transfer ownership.

        Assert.True(
            membership.TransferOwnership(
                game.ReplicatedEntity,
                remote.Id));

        Assert.False(
            membership.IsOwner(
                local.Id,
                game.ReplicatedEntity));

        // Tick 2: automatically scheduled remote command.

        Assert.True(
            client.TryGetTargetTick(
                out var automaticTargetTick));

        Assert.Equal(
            server.NextTick,
            automaticTargetTick);

        Assert.True(
            client.SendCommand(
                new AddValueCommand(5)));

        game.Update(default);

        Assert.Equal(10, game.Value);

        Step();

        Assert.Equal(15, game.Value);
        Assert.Equal(15, game.CompletedValue);

        // Tick 3: explicit command scheduling.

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
                new AddValueCommand(1000)
                }));

        game.Update(default);

        Assert.Equal(15, game.Value);

        Step();

        // Unauthorized local and invalid remote commands
        // are rejected.

        Assert.Equal(35, game.Value);
        Assert.Equal(35, game.CompletedValue);

        // Tick 4: late command is rejected.

        Assert.True(
            client.SendCommand(
                explicitTargetTick,
                new AddValueCommand(100)));

        game.Update(default);

        Step();

        Assert.Equal(35, game.Value);
        Assert.Equal(35, game.CompletedValue);
        Assert.Equal(4, game.CompletedStepCount);

        // Tick 5: simulation proceeds without packets.

        Step();

        Assert.Equal(35, game.Value);
        Assert.Equal(35, game.CompletedValue);
        Assert.Equal(5, game.CompletedStepCount);

        // Replication is published on even ticks.

        var lastPublishedTick = new Tick(
            (server.NextTick.Value - 1) & ~1UL);

        // Disconnect.

        client.Disconnect();

        Assert.False(client.IsReady);
        Assert.False(client.CanSendCommands);
        Assert.False(client.TryEstimateServerTick(out _));
        Assert.False(client.TryGetTargetTick(out _));

        Assert.False(
            client.SendCommand(
                new AddValueCommand(100)));

        Assert.False(
            client.SendCommand(
                server.NextTick,
                new AddValueCommand(100)));

        Pump();

        Assert.Equal(
            ClientCompositionState.Disconnected,
            client.State);

        Assert.False(client.CanSendCommands);
        Assert.False(client.TryEstimateServerTick(out _));

        Assert.Equal(0, client.ReplicaCount);
        Assert.False(clientWorld.Exists(replicaEntity));
        Assert.Empty(server.Protocol.Peers);

        // Reconnect using the same composition.

        Connect();

        Assert.Equal(
            ClientCompositionState.Connecting,
            client.State);

        Assert.False(client.CanSendCommands);
        Assert.False(client.TryEstimateServerTick(out _));
        Assert.False(client.TryGetTargetTick(out _));

        Assert.False(
            client.SendCommand(
                new AddValueCommand(100)));

        Pump();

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

        // Previous timing information must not survive
        // reconnect.

        Assert.False(client.CanSendCommands);
        Assert.False(client.TryGetTargetTick(out _));

        // Publish a fresh timing sample.

        serverClock.Advance(
            TimeSpan.FromMilliseconds(100));

        clientClock.Advance(
            TimeSpan.FromMilliseconds(100));

        Pump();

        Assert.True(client.CanSendCommands);

        Assert.True(
            client.TryEstimateServerTick(
                out var reconnectedEstimatedTick));

        Assert.Equal(
            server.NextTick,
            reconnectedEstimatedTick);

        Assert.True(
            client.TryGetTargetTick(
                out var reconnectedTargetTick));

        Assert.Equal(
            server.NextTick + 1UL,
            reconnectedTargetTick);

        // Grant ownership to the new participant.

        var reconnectedPeer =
            Assert.Single(server.Protocol.Peers);

        Assert.True(
            server.IsPeerReady(
                reconnectedPeer.ConnectionId));

        Assert.True(
            membership.TryGetParticipantByClient(
                reconnectedPeer.ClientId,
                out var reconnectedParticipant));

        Assert.True(
            membership.GrantOwnership(
                reconnectedParticipant!.Id,
                game.ReplicatedEntity));

        // Automatic scheduling works after reconnect.

        Assert.True(
            client.SendCommand(
                new AddValueCommand(7)));

        game.Update(default);

        Assert.Equal(35, game.Value);

        // Tick 6: command must not execute early.

        Step();

        Assert.Equal(35, game.Value);

        // Tick 7: execute the scheduled command.

        Assert.Equal(
            reconnectedTargetTick,
            server.NextTick);

        Step();

        Assert.Equal(42, game.Value);
        Assert.Equal(42, game.CompletedValue);

        // Dispose.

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
            Action<ServerProbeGame>? stepCompleted = null, IClock? tickClock = null)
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
                admissionPolicy: admissionPolicy,
                simulationRate: runtime.SimulationRate,
                tickClock: tickClock);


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
    Func<NetworkPeer, bool>? admissionPolicy = null, SimulationRate? simulationRate = null, IClock? tickClock = null)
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
            },tickClock);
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