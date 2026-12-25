using Engine.Core.Commands;
using Engine.Core.Math;
using Engine.Core.Replays;
using Engine.Core.Time;
using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Hosting.Server;
using Engine.Networking.Authority;
using Engine.Networking.Connections;
using Engine.Networking.GameSessions.Commands;
using Engine.Networking.GameSessions.Integration;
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

        using var server = new ServerComposition(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Server,
                Identity),
            new ReplayCommandRegistry());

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
                var server = new ServerComposition(
                    new LoopbackTransport(),
                    new NetworkProtocolOptions(
                        NetworkProtocolRole.Server,
                        Identity),
                    registry);

                game = new ServerProbeGame(
                    runtime,
                    server,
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

        using var server = new ServerComposition(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Server,
                Identity),
            registry);

        var game = new ServerProbeGame(
            runtime,
            server,
            endpoint);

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

        using var server = new ServerComposition(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Server,
                Identity),
            new ReplayCommandRegistry());

        server.Start(endpoint);

        server.Dispose();
        server.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () => server.Update());

        using var replacement = new ServerComposition(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Server,
                Identity),
            new ReplayCommandRegistry());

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

        var serverNode = new NetworkNode(
            new NetworkNodeId(1),
            serverEndpoint);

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

        using var server = new ServerComposition(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Server,
                Identity),
            commandRegistry);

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
            server,
            new NetworkListenEndpoint(
                serverEndpoint.Host,
                serverEndpoint.Port),
            serverNode,
            registry);

        server.AdmissionPolicy = _ => approve;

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
                server.Replication!.PeerCount);

            Assert.False(clientReplication.IsReady);

            game.Shutdown();

            return;
        }

        Assert.True(clientReplication.IsReady);

        var peer = Assert.Single(
            server.Protocol.Peers);

        Assert.True(
            server.Replication!.TryGetPeerState(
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
            server.Replication.PeerCount);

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

        using var server = new ServerComposition(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Server,
                Identity),
            registry);

        using var client = new NetworkSession(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Client,
                Identity));

        var clientCommands =
            new NetworkCommandSender(
                client,
                registry);

        var game = new ServerProbeGame(
            runtime,
            server,
            endpoint);

        game.Initialize();

        client.Start(
            new NetworkListenEndpoint(
                "server-simulation-client",
                28304));

        var connection = client.Connect(
            new NetworkEndpoint(
                endpoint.Host,
                endpoint.Port));

        for (var i = 0; i < 10; i++)
        {
            client.Update();
            game.Update(default);
        }

        Assert.True(
            Assert.Single(server.Protocol.Peers)
                .ClientId.IsValid);

        var remotePeer =
            Assert.Single(server.Protocol.Peers);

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
            clientCommands.Send(
                connection.Id,
                new NetworkCommandEnvelope(
                    1,
                    new Tick(1),
                    new ICommand[]
                    {
                new AddValueCommand(100)
                    })));

        game.Update(default);

        Assert.Equal(0, game.Value);
        Assert.Equal(0, game.CompletedValue);

        game.FixedUpdate(
            new SimulationTime(
                Fixed32.FromRatio(1, 20),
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

        // Tick 2: remote participant owns the entity.

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            game.SubmitLocalCommand(
                new AddValueCommand(100)));

        Assert.True(
            clientCommands.Send(
                connection.Id,
                new NetworkCommandEnvelope(
                    2,
                    new Tick(2),
                    new ICommand[]
                    {
                new AddValueCommand(20),

                // Invalid game command value.
                new AddValueCommand(1000)
                    })));

        game.Update(default);

        Assert.Equal(10, game.Value);

        game.FixedUpdate(
            new SimulationTime(
                Fixed32.FromRatio(1, 20),
                new Tick(2)));

        // Local command and invalid remote command are rejected.

        Assert.Equal(30, game.Value);
        Assert.Equal(30, game.CompletedValue);

        // Send duplicate and late input.

        Assert.True(
            clientCommands.Send(
                connection.Id,
                new NetworkCommandEnvelope(
                    2,
                    new Tick(3),
                    new ICommand[]
                    {
                new AddValueCommand(100)
                    })));

        Assert.True(
            clientCommands.Send(
                connection.Id,
                new NetworkCommandEnvelope(
                    3,
                    new Tick(2),
                    new ICommand[]
                    {
                new AddValueCommand(100)
                    })));

        game.Update(default);

        // Tick 3 proceeds without valid input.

        game.FixedUpdate(
            new SimulationTime(
                Fixed32.FromRatio(1, 20),
                new Tick(3)));

        Assert.Equal(30, game.Value);
        Assert.Equal(30, game.CompletedValue);
        Assert.Equal(3, game.CompletedStepCount);

        // Tick 4 proceeds without receiving any packets.

        game.FixedUpdate(
            new SimulationTime(
                Fixed32.FromRatio(1, 20),
                new Tick(4)));

        Assert.Equal(30, game.Value);
        Assert.Equal(30, game.CompletedValue);
        Assert.Equal(4, game.CompletedStepCount);

        game.Shutdown();
    }

    private sealed class ServerProbeGame : EngineGame
    {
        private readonly NetworkListenEndpoint? _listenEndpoint;

        private readonly NetworkNode? _serverNode;

        private readonly ReplicatedComponentRegistry?
            _replicationRegistry;

        private readonly Action<ServerProbeGame>?
            _stepCompleted;
        private readonly ServerComposition _server;
        public EntityId ReplicatedEntity { get; private set; }

        public bool ReplicationEnabled { get; set; }
        private CommandHandlerSubscription? _subscription;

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
            ServerComposition server,
            NetworkListenEndpoint? listenEndpoint = null,
            NetworkNode? serverNode = null,
            ReplicatedComponentRegistry? replicationRegistry = null,
            Action<ServerProbeGame>? stepCompleted = null)
            : base(runtime)
        {
            _server = server;
            _listenEndpoint = listenEndpoint;
            _serverNode = serverNode;
            _replicationRegistry = replicationRegistry;
            _stepCompleted = stepCompleted;
        }
        protected override void OnInitialize()
        {
            _server.ConfigureMembership(Runtime.EcsWorld);

            _server.ConfigureCommandIngress(
                Runtime.Commands,
                AuthorizeCommand,
                new Tick(1));

            var membership = _server.Membership!;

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

            if (_serverNode is { } serverNode &&
                _replicationRegistry is not null)
            {
                _server.ConfigureReplication(
                    Runtime.EcsWorld,
                    serverNode,
                    _replicationRegistry);

                ReplicationEnabled = true;
            }

            if (_listenEndpoint is { } endpoint)
            {
                _server.Start(endpoint);
            }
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
    private sealed class ServerComposition : IDisposable
    {
        private readonly NetworkSession _session;
        private readonly ReplayCommandRegistry _commandRegistry;

        private ServerCommandIngress? _ingress;

        private NetworkCommandReceiver? _receiver;

        private ulong _localSequence;

        private bool _disposed;
        private GameSession? _gameSession;
        private PeerMembershipAdapter? _membership;
        public GameSessionParticipant? LocalParticipant { get; private set; }
        public GameSession? Membership => _gameSession;
        public ServerReplicationService? Replication =>
            _replication;
        public Func<NetworkPeer, bool>? AdmissionPolicy { get; set; }

        public NetworkPeerProtocol Protocol =>
            _session.Protocol!;

        private ServerReplicationService? _replication;
        private ServerReplicationChannel? _replicationChannel;

        private readonly List<ConnectionId>
            _replicationCandidates = new();
        private NetworkIdentityMapSynchronizer? _identitySynchronizer;


        public ServerComposition(
    INetworkTransport transport,
    NetworkProtocolOptions protocolOptions,
    ReplayCommandRegistry commandRegistry)
        {
            ArgumentNullException.ThrowIfNull(transport);
            ArgumentNullException.ThrowIfNull(protocolOptions);
            ArgumentNullException.ThrowIfNull(commandRegistry);

            if (protocolOptions.Role != NetworkProtocolRole.Server)
            {
                throw new ArgumentException(
                    "Server protocol role is required.",
                    nameof(protocolOptions));
            }

            NetworkSession? session = null;

            try
            {
                session = new NetworkSession(
                    transport,
                    protocolOptions);

                _commandRegistry = commandRegistry;

                _session = session;
            }
            catch
            {
                try
                {
                    if (session is not null)
                    {
                        session.Dispose();
                    }
                    else
                    {
                        transport.Dispose();
                    }
                }
                catch
                {
                    // Preserve the original initialization error.
                }

                throw;
            }
        }
        public void ConfigureMembership(World world, Func<NetworkPeer, bool>? approve = null)
        {
            if (_session.IsStarted || _gameSession is not null)
            {
                throw new InvalidOperationException("Membership must be configured once before start.");
            }

            var game = new GameSession(world);
            try
            {
                LocalParticipant = game.AddLocalParticipant();
                _membership = new PeerMembershipAdapter(_session, game, approve ?? AdmissionPolicy ?? (_ => true));
                _gameSession = game;
            }
            catch
            {
                game.Dispose();
                throw;
            }
        }

        public void ConfigureCommandIngress(
    CommandQueue commandQueue,
    CommandAuthorizationPolicy authorize,
    Tick initialTick)
        {
            ObjectDisposedException.ThrowIf(
                _disposed,
                this);

            ArgumentNullException.ThrowIfNull(commandQueue);
            ArgumentNullException.ThrowIfNull(authorize);

            if (_session.IsStarted ||
                _gameSession is null ||
                _membership is null ||
                _ingress is not null)
            {
                throw new InvalidOperationException(
                    "Command ingress must be configured once " +
                    "after membership and before session start.");
            }

            var ingress = new ServerCommandIngress(
                _gameSession,
                _membership,
                commandQueue,
                authorize,
                initialTick);

            try
            {
                _receiver = new NetworkCommandReceiver(
                    _session,
                    _membership,
                    ingress,
                    _commandRegistry);

                _ingress = ingress;
            }
            catch
            {
                ingress.Dispose();

                throw;
            }
        }

        private void RegisterReplicationPeers()
        {
            if (_replication is null ||
                _replicationChannel is null ||
                !_replication.IsWorldStateCurrent)
            {
                return;
            }

            _replicationCandidates.Clear();

            try
            {
                foreach (var peer in Protocol.Peers)
                {
                    if (peer.State != NetworkPeerState.Admitted)
                    {
                        continue;
                    }

                    if (ResolveBindingVersion(
                            peer.ConnectionId) == 0)
                    {
                        continue;
                    }

                    if (_replication.TryGetPeerState(
                            peer.ConnectionId,
                            out _))
                    {
                        continue;
                    }

                    _replicationCandidates.Add(
                        peer.ConnectionId);
                }

                foreach (var connectionId in
                         _replicationCandidates)
                {
                    _replicationChannel.TryRegisterPeer(
                        connectionId);
                }
            }
            finally
            {
                _replicationCandidates.Clear();
            }
        }

        public CommandSubmissionResult SubmitLocalCommand(
    ICommand command)
        {
            ObjectDisposedException.ThrowIf(
                _disposed,
                this);

            ArgumentNullException.ThrowIfNull(command);

            var ingress = _ingress ??
                throw new InvalidOperationException(
                    "Command ingress is not configured.");

            if (LocalParticipant is not { IsActive: true } participant)
            {
                return CommandSubmissionResult.ParticipantInactive;
            }

            var sequence = checked(_localSequence + 1);

            var envelope = new NetworkCommandEnvelope(
                sequence,
                ingress.NextTick,
                new ICommand[] { command });

            var result = ingress.SubmitLocal(
                participant.Id,
                envelope);

            if (result == CommandSubmissionResult.Accepted)
            {
                _localSequence = sequence;
            }

            return result;
        }
        public void ConfigureReplication(
    World world,
    NetworkNode serverNode,
    ReplicatedComponentRegistry registry)
        {
            ObjectDisposedException.ThrowIf(
                _disposed,
                this);

            ArgumentNullException.ThrowIfNull(world);
            ArgumentNullException.ThrowIfNull(registry);

            if (_session.IsStarted ||
                _replication is not null ||
                _membership is null)
            {
                throw new InvalidOperationException(
                    "Replication must be configured once " +
                    "after membership and before session start.");
            }

            var entityMap = new NetworkEntityMap(world);

            var stateService =
                new ReplicationStateService(registry);

            var authority = new FixedNetworkAuthority(
                serverNode.Id,
                serverNode.Id);

            var synchronizer =
                new NetworkIdentityMapSynchronizer(
                    world,
                    entityMap,
                    authority);

            ServerReplicationService? replication = null;
            ServerReplicationChannel? channel = null;

            try
            {
                synchronizer.Reconcile();

                replication = new ServerReplicationService(
                    world,
                    entityMap,
                    stateService,
                    SerializationContext.Default);

                channel = new ServerReplicationChannel(
                    _session,
                    replication,
                    ResolveBindingVersion);

                // Initial completed state before simulation starts.
                replication.CaptureCompletedState(default);

                _identitySynchronizer = synchronizer;
                _replication = replication;
                _replicationChannel = channel;
            }
            catch
            {
                try
                {
                    channel?.Dispose();
                }
                finally
                {
                    try
                    {
                        replication?.Dispose();
                    }
                    finally
                    {
                        synchronizer.Dispose();
                    }
                }

                throw;
            }
        }

        private ulong ResolveBindingVersion(
    ConnectionId connectionId)
        {
            return _membership?.TryGetParticipant(
                connectionId,
                out var participant) == true
                ? participant!.BindingVersion
                : 0;
        }

        public void Start(
            NetworkListenEndpoint? endpoint = null)
        {
            ObjectDisposedException.ThrowIf(
                _disposed,
                this);

            _session.Start(endpoint);
        }

        public void Update()
        {
            ObjectDisposedException.ThrowIf(
                _disposed,
                this);

            _session.Update();

            _membership?.ProcessPendingAdmissions();

            if (_replication is null ||
                _replicationChannel is null)
            {
                return;
            }

            RegisterReplicationPeers();

            _replicationChannel.Update();
        }

        public void ProcessCommands(Tick tick)
        {
            ObjectDisposedException.ThrowIf(
                _disposed,
                this);

            var ingress = _ingress ??
                throw new InvalidOperationException(
                    "Command ingress is not configured.");

            ingress.ProcessTick(tick);
        }
        public void PublishCompletedState(Tick tick)
        {
            ObjectDisposedException.ThrowIf(
                _disposed,
                this);

            if (_identitySynchronizer is null ||
                _replication is null ||
                _replicationChannel is null)
            {
                return;
            }
            if (!_replication.IsWorldStateCurrent)
            {
                _replication.ResetAfterWorldRestore();
            }

            _identitySynchronizer.Reconcile();

            _replication.CaptureCompletedState(tick);
        }
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            List<Exception>? errors = null;

            void Release(IDisposable? resource)
            {
                try
                {
                    resource?.Dispose();
                }
                catch (Exception exception)
                {
                    (errors ??= new()).Add(exception);
                }
            }

            Release(_receiver);
            Release(_ingress);

            Release(_replicationChannel);
            Release(_replication);
            Release(_identitySynchronizer);

            Release(_session);
            Release(_membership);
            Release(_gameSession);

            _receiver = null;
            _ingress = null;

            _replicationChannel = null;
            _replication = null;
            _identitySynchronizer = null;

            _replicationCandidates.Clear();

            if (errors is { Count: 1 })
            {
                System.Runtime.ExceptionServices
                    .ExceptionDispatchInfo
                    .Capture(errors[0])
                    .Throw();
            }

            if (errors is { Count: > 1 })
            {
                throw new AggregateException(
                    "Server composition cleanup failed.",
                    errors);
            }
        }
    }
}