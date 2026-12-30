using Engine.Core.Commands;
using Engine.Core.Math;
using Engine.Core.Time;
using Engine.ECS;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Networking.Composition.Server;
using Engine.Networking.Connections;
using Engine.Networking.GameSessions.Commands;
using Engine.Networking.GameSessions.Participants;
using Engine.Networking.Protocol;
using Engine.Networking.Replication;
using Engine.Networking.Simulation;
using Engine.Networking.Topology;
using Engine.Networking.Transport;
using Engine.Runtime;
using Game.Sandbox.Multiplayer.Shared;

namespace Game.Sandbox.Multiplayer.Server;

public sealed class MultiplayerServer :
    ICommandHandler<MovePlayerCommand>,
    IDisposable
{
    private static readonly Fixed32 MoveSpeed =
        Fixed32.FromInt(160);

    private static readonly Fixed32 WorldLimit =
        Fixed32.FromInt(500);

    private readonly World _world;

    private readonly ServerComposition _server;

    private readonly NetworkListenEndpoint _endpoint;

    private readonly CommandHandlerSubscription _subscription;

    private readonly Dictionary<ParticipantId, EntityId>
        _players = new();

    private readonly Dictionary<NetworkEntityId, EntityId>
        _entities = new();

    private readonly Dictionary<EntityId, FixedVector2>
        _movement = new();

    private readonly List<ParticipantId>
        _departed = new();

    private readonly Fixed32 _movementDelta;

    private ulong _lastNetworkEntityId;

    private bool _disposed;

    public MultiplayerServer(
        EngineRuntime runtime,
        NetworkListenEndpoint endpoint,
        bool createLocalParticipant)
    {
        _world = runtime.EcsWorld;
        _endpoint = endpoint;

        _movementDelta =
            MoveSpeed * runtime.SimulationRate.SimulationDelta;

        _server = new ServerComposition(
            new ReliableNetworkTransport(
    new UdpTransport()),
            _world,
            runtime.Commands,
            MultiplayerRegistry.CreateCommandRegistry(),
            new ServerCompositionOptions
            {
                Protocol = new NetworkProtocolOptions(
                    NetworkProtocolRole.Server,
                    MultiplayerRegistry.Identity),

                ServerNode = new NetworkNode(
                    new NetworkNodeId(1),
                    new NetworkEndpoint(
                        endpoint.Host,
                        endpoint.Port)),

                ReplicationRegistry =
                    MultiplayerRegistry.CreateReplicationRegistry(),

                AuthorizeCommand = AuthorizeCommand,

                CreateLocalParticipant =
                    createLocalParticipant,

                SimulationRate = runtime.SimulationRate
            });
        _server.Protocol.PeerClosed += OnPeerClosed;
        _server.PeerFaulted += OnReplicationPeerFaulted;
        try
        {
            _subscription =
                runtime.Simulation.CommandDispatcher
                    .Register<MovePlayerCommand>(this);
        }
        catch
        {
            _server.Dispose();
            throw;
        }
    }
    private void OnReplicationPeerFaulted(
        ReplicationPeerFault fault)
    {
        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss.fff}] " +
            $"Replication fault: {fault.ConnectionId}, " +
            $"Reason: {fault.Reason}");
    }

    private void OnPeerClosed(
    NetworkPeer peer,
    NetworkPeerCloseReason reason)
    {
        Console.WriteLine(
            $"[{DateTime.Now:HH:mm:ss.fff}] " +
            $"Peer closed: {peer.ConnectionId}, " +
            $"Reason: {reason}, " +
            $"Remote reason: {peer.RemoteCloseReason}");
    }
    public int PlayerCount =>
        _players.Count;

    public NetworkEntityId LocalPlayerId
    {
        get
        {
            if (_server.LocalParticipant is { } participant &&
                _players.TryGetValue(
                    participant.Id,
                    out var entity) &&
                _world.Exists(entity))
            {
                return _world
                    .GetReadOnly<NetworkIdentity>(entity).Id;
            }

            return NetworkEntityId.Invalid;
        }
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_server.LocalParticipant is { } participant)
        {
            EnsurePlayer(participant);
        }

        _server.Start(_endpoint);
    }

    public void Update()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _server.Update();
    }

    public void BeforeFixedUpdate(SimulationTime time)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        SynchronizePlayers();

        _movement.Clear();

        _server.ProcessCommands(time.Tick);
    }

    public void AfterFixedUpdate(SimulationTime time)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        ApplyMovement();

        _server.PublishCompletedState(time.Tick);
    }

    public CommandSubmissionResult SubmitLocalMovement(
        int x,
        int y)
    {
        return _server.SubmitLocalCommand(
            new MovePlayerCommand(
                LocalPlayerId.Value,
                x,
                y));
    }

    private void SynchronizePlayers()
    {
        _departed.Clear();

        foreach (var entry in _players)
        {
            if (!_server.Membership.TryGetParticipant(
                    entry.Key,
                    out var participant) ||
                !participant.IsActive ||
                !_world.Exists(entry.Value))
            {
                _departed.Add(entry.Key);
            }
        }

        foreach (var participantId in _departed)
        {
            RemovePlayer(participantId);
        }

        _departed.Clear();

        if (_server.LocalParticipant is
            { IsActive: true } local)
        {
            EnsurePlayer(local);
        }

        foreach (var peer in _server.Protocol.Peers)
        {
            if (peer.State != NetworkPeerState.Admitted)
            {
                continue;
            }

            if (_server.Membership.TryGetParticipantByClient(
                    peer.ClientId,
                    out var participant) &&
                participant.IsActive)
            {
                EnsurePlayer(participant);
            }
        }
    }

    private void EnsurePlayer(
        GameSessionParticipant participant)
    {
        if (_players.ContainsKey(participant.Id))
        {
            return;
        }

        var networkId = new NetworkEntityId(
            checked(++_lastNetworkEntityId));

        var entity = _world.CreateEntity();

        try
        {
            var spawnIndex =
                (int)((networkId.Value - 1) % 25);

            var position = new FixedVector2(
                Fixed32.FromInt(
                    (spawnIndex % 5 - 2) * 48),
                Fixed32.FromInt(
                    (spawnIndex / 5 - 2) * 48));

            _world.Add(
                entity,
                new NetworkIdentity(networkId));

            _world.Add(
                entity,
                new WorldTransform2D(position));

            _world.Add(
                entity,
                new MultiplayerPlayer(
                    participant.ClientId.Value));

            if (!_server.Membership.GrantOwnership(
                    participant.Id,
                    entity))
            {
                throw new InvalidOperationException(
                    "Failed to grant player ownership.");
            }

            _players.Add(participant.Id, entity);
            _entities.Add(networkId, entity);
        }
        catch
        {
            _players.Remove(participant.Id);
            _entities.Remove(networkId);

            _world.DestroyEntity(entity);

            throw;
        }
    }

    private void RemovePlayer(
        ParticipantId participantId)
    {
        if (!_players.Remove(
                participantId,
                out var entity))
        {
            return;
        }

        _movement.Remove(entity);

        // Remove the mapping even if the entity
        // has already been destroyed.

        NetworkEntityId networkId = default;

        foreach (var entry in _entities)
        {
            if (entry.Value == entity)
            {
                networkId = entry.Key;
                break;
            }
        }

        if (networkId.IsValid)
        {
            _entities.Remove(networkId);
        }

        if (_world.Exists(entity))
        {
            _world.DestroyEntity(entity);
        }
    }

    private bool AuthorizeCommand(
        in CommandContext context,
        ICommand command)
    {
        if (command is not MovePlayerCommand move)
        {
            return false;
        }

        if (move.X is < -1 or > 1 ||
            move.Y is < -1 or > 1)
        {
            return false;
        }

        return TryResolvePlayer(
                   move.NetworkEntityId,
                   out var entity) &&
               _server.Membership.IsOwner(
                   context.ParticipantId,
                   entity);
    }

    private bool TryResolvePlayer(
        ulong networkId,
        out EntityId entity)
    {
        return _entities.TryGetValue(
                   new NetworkEntityId(networkId),
                   out entity) &&
               _world.Exists(entity) &&
               _world.Has<MultiplayerPlayer>(entity) &&
               _world.Has<WorldTransform2D>(entity);
    }

    public void Handle(MovePlayerCommand command)
    {
        if (command.X is < -1 or > 1 ||
            command.Y is < -1 or > 1)
        {
            return;
        }

        if (!TryResolvePlayer(
                command.NetworkEntityId,
                out var entity))
        {
            return;
        }

        var direction = new FixedVector2(
            Fixed32.FromInt(command.X),
            Fixed32.FromInt(command.Y));

        if (command.X != 0 && command.Y != 0)
        {
            direction = direction.Normalize();
        }

        _movement[entity] = direction;
    }

    private void ApplyMovement()
    {
        foreach (var entry in _movement)
        {
            if (!_world.Exists(entry.Key) ||
                !_world.Has<WorldTransform2D>(entry.Key))
            {
                continue;
            }

            ref var transform =
                ref _world.Get<WorldTransform2D>(entry.Key);

            var position =
                transform.Position +
                entry.Value * _movementDelta;

            transform.Position = new FixedVector2(
                Fixed32.Clamp(
                    position.X,
                    -WorldLimit,
                    WorldLimit),

                Fixed32.Clamp(
                    position.Y,
                    -WorldLimit,
                    WorldLimit));
        }

        _movement.Clear();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            _server.PeerFaulted -= OnReplicationPeerFaulted;
            _server.Protocol.PeerClosed -= OnPeerClosed;
            _server.Dispose();
        }
        finally
        {
            try
            {
                _subscription.Dispose();
            }
            finally
            {
                foreach (var entity in _players.Values)
                {
                    if (_world.Exists(entity))
                    {
                        _world.DestroyEntity(entity);
                    }
                }

                _players.Clear();
                _entities.Clear();
                _movement.Clear();
                _departed.Clear();
            }
        }
    }
}