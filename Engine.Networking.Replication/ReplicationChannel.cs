using Engine.ECS;
using Engine.Networking.Authority;
using Engine.Networking.Connections;
using Engine.Networking.Messaging;
using Engine.Networking.Packets;
using Engine.Networking.Sessions;
using Engine.Networking.Topology;
using Engine.Serialization.Binary;

namespace Engine.Networking.Replication;

public sealed class ReplicationChannel :
    IDisposable
{
    private static readonly PacketId ReplicationPacketId =
        new(3);
    private readonly SerializationContext _context;
    private readonly ReplicationEntityService _entityService;
    private readonly NetworkMessageChannel _messages;
    private readonly World _world;
    private readonly NetworkEntityMap _entityMap;
    private readonly NetworkNode _authorityNode;
    private readonly INetworkAuthority _authority;
    private bool _disposed;
    private readonly NetworkSession _session;
    private readonly ReplicationStateService _stateService;

    private readonly Func<ConnectionId, bool>? _canReplicate;
    private readonly bool _manualInitialSync;
    private readonly Dictionary<ConnectionId, ulong> _ready = new();
    private readonly HashSet<ConnectionId> _inProgress = new();
    private readonly Func<ConnectionId, ulong>? _bindingVersion;

    public ReplicationChannel(
        NetworkSession session,
        World world,
        NetworkEntityMap entityMap,
        ReplicationStateService stateService,
        ReplicationEntityService entityService,
        INetworkAuthority authority,
        NetworkNode authorityNode,
        SerializationContext context)
        : this(session, world, entityMap, stateService, entityService,
            authority, authorityNode, context, false, null)
    {
    }

    public ReplicationChannel(
        NetworkSession session,
        World world,
        NetworkEntityMap entityMap,
        ReplicationStateService stateService,
        ReplicationEntityService entityService,
        INetworkAuthority authority,
        NetworkNode authorityNode,
        SerializationContext context,
        bool manualInitialSync,
        Func<ConnectionId, bool>? canReplicate,
        Func<ConnectionId, ulong>? bindingVersion = null)
    {
        if (manualInitialSync && canReplicate is null)
        {
            throw new ArgumentNullException(nameof(canReplicate));
        }

        if (manualInitialSync && bindingVersion is null)
        {
            throw new ArgumentNullException(nameof(bindingVersion));
        }

        _bindingVersion = bindingVersion;
        _manualInitialSync = manualInitialSync;
        _canReplicate = canReplicate;
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(entityMap);
        ArgumentNullException.ThrowIfNull(entityService);
        ArgumentNullException.ThrowIfNull(authority);
        ArgumentNullException.ThrowIfNull(stateService);

        if (!authorityNode.Id.IsValid)
        {
            throw new ArgumentException(
                "Authority node ID must be valid.",
                nameof(authorityNode));
        }
        if (authorityNode.Id !=
    authority.AuthorityNode)
        {
            throw new ArgumentException(
                "Authority node does not match the configured authority.",
                nameof(authorityNode));
        }
        _stateService = stateService;

        _authority =
            authority;

        _authorityNode =
            authorityNode;
        _session =
    session;

        _world =
            world;

        _entityMap =
            entityMap;

        _context = context;

        _entityService =
            entityService;

        _messages =
            new NetworkMessageChannel(
                session,
                context);

        _messages.Register(
            ReplicationPacketId,
            new ReplicationMessageSerializer(),
            OnMessage);

        session.ApplicationConnectionReady += OnConnectionReady;
        if (_manualInitialSync)
        {
            session.ConnectionDisconnected += OnDisconnected;
        }
    }

    private void OnConnectionReady(
    NetworkConnection connection)
    {
        if (!_manualInitialSync && _authority.HasAuthority)
        {
            SendInitialState(connection.Id);
        }
    }

    /// <summary>Starts replication for an explicitly approved connection.</summary>
    public bool TryInitialSync(ConnectionId connection)
    {
        EnsureNotDisposed();
        if (!_manualInitialSync || !_authority.HasAuthority ||
            _inProgress.Contains(connection) ||
            !_session.TryGetConnection(connection, out var current) ||
            current is null ||
            (_session.Protocol is { } protocol &&
             !protocol.TryGetClientId(connection, out _)))
        {
            return false;
        }

        var version = _bindingVersion!(connection);
        if (version == 0 || _canReplicate?.Invoke(connection) != true ||
            (_ready.TryGetValue(connection, out var ready) && ready == version))
        {
            return false;
        }

        _ready.Remove(connection);
        _inProgress.Add(connection);
        try
        {
            if (SendInitialState(connection, version) && IsBindingCurrent(connection, version))
            {
                _ready.Add(connection, version);
                return true;
            }

            _session.Disconnect(connection);
            return false;
        }
        catch
        {
            _session.Disconnect(connection);
            throw;
        }
        finally
        {
            _inProgress.Remove(connection);
        }
    }

    private bool IsBindingCurrent(ConnectionId connection, ulong version) =>
        !_disposed && version != 0 &&
        _canReplicate?.Invoke(connection) == true &&
        _bindingVersion!(connection) == version &&
        (_session.Protocol is not { } protocol ||
         protocol.TryGetClientId(connection, out _)) &&
        _session.TryGetConnection(connection, out var current) && current is not null;

    private bool SendInitialState(ConnectionId connection, ulong version = 0)
    {
        foreach (var mapping in
                 _entityMap.GetMappings())
        {
            if (!_world.Exists(
                    mapping.Entity))
            {
                continue;
            }

            var state =
                _stateService.Capture(
                    _world,
                    _entityMap,
                    mapping.Entity,
                    _context);

            // Initial sync is currently a one-shot burst. Never leave a
            // live peer with an incomplete baseline after a rejected send.
            // Incremental snapshot scheduling belongs to replication lifecycle.
            if (!(version == 0 ? SendSpawn(connection, state) :
                IsBindingCurrent(connection, version) &&
                SendMessage(connection, ReplicationMessage.Spawn(state))))
            {
                if (version == 0) _session.Disconnect(connection);
                return false;
            }
        }

        return true;
    }

    public bool SendSpawn(
        ConnectionId connection,
        ReplicatedEntityState state)
    {
        return Send(
            connection,
            ReplicationMessage.Spawn(
                state));
    }

    public bool SendUpdate(
        ConnectionId connection,
        ReplicatedEntityState state)
    {
        return Send(
            connection,
            ReplicationMessage.Update(
                state));
    }

    public bool SendDespawn(
        ConnectionId connection,
        NetworkEntityId networkId)
    {
        return Send(
            connection,
            ReplicationMessage.Despawn(
                networkId));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _session.ApplicationConnectionReady -=
            OnConnectionReady;

        if (_manualInitialSync)
        {
            _session.ConnectionDisconnected -= OnDisconnected;
        }

        _ready.Clear();
        _inProgress.Clear();
        _messages.Dispose();

        _disposed =
            true;
    }

    private bool Send(
        ConnectionId connection,
        ReplicationMessage message)
    {
        EnsureNotDisposed();

        if (!_authority.HasAuthority ||
            (_manualInitialSync && (_inProgress.Contains(connection) ||
                !_ready.TryGetValue(connection, out var version) ||
                !IsBindingCurrent(connection, version))) ||
            (_canReplicate is not null && !_canReplicate(connection)))
        {
            return false;
        }

        return SendMessage(connection, message);
    }

    private bool SendMessage(ConnectionId connection, ReplicationMessage message)
    {
        return _messages.Send(
            connection,
            new NetworkMessage<ReplicationMessage>(
                ReplicationPacketId,
                NetworkChannel.Reliable,
                message));
    }

    private void OnMessage(
        ConnectionId connection,
        ReplicationMessage message)
    {
        if (_authority.HasAuthority)
        {
            return;
        }

        if (!_session.TryGetConnection(
                connection,
                out var networkConnection) ||
            networkConnection is null)
        {
            return;
        }

        if (networkConnection.Endpoint !=
            _authorityNode.Endpoint)
        {
            return;
        }

        try
        {
            switch (message.Operation)
            {
                case ReplicationOperation.Spawn:
                    _entityService.Spawn(
                        _world,
                        _entityMap,
                        message.State,
                        _context);
                    break;

                case ReplicationOperation.Update:
                    _entityService.Update(
                        _world,
                        _entityMap,
                        message.State,
                        _context);
                    break;

                case ReplicationOperation.Despawn:
                    _entityService.Despawn(
                        _world,
                        _entityMap,
                        message.State.Id);
                    break;

                default:
                    throw new InvalidDataException(
                        $"Unknown replication operation '{message.Operation}'.");
            }
        }
        catch (InvalidDataException)
        {
            // Invalid remote replication payload is ignored.
        }
        catch (InvalidOperationException)
        {
            // Invalid remote replication state is ignored.
        }
    }

    private void OnDisconnected(NetworkConnection connection) =>
        _ready.Remove(connection.Id);

    private void EnsureNotDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }
}