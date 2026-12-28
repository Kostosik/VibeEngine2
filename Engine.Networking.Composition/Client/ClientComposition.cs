using Engine.Core.Replays;
using Engine.Core.Time;
using Engine.ECS;
using Engine.ECS.Entities;
using Engine.Networking.Connections;
using Engine.Networking.Protocol;
using Engine.Networking.Replication;
using Engine.Networking.Sessions;
using Engine.Networking.Simulation;
using Engine.Networking.Transport;
using Engine.Core.Commands;
using System.Runtime.ExceptionServices;

namespace Engine.Networking.Composition.Client;

/// <summary>
/// Coordinates authoritative client networking subsystems.
/// All operations must run on the owning application thread.
/// </summary>
public sealed class ClientComposition : IDisposable
{
    private bool _disconnectRequested;
    private readonly NetworkSession _session;

    private readonly NetworkEntityMap _entityMap;

    private readonly ClientReplicationService _replication;

    private readonly ClientReplicationChannel _replicationChannel;

    private readonly NetworkCommandSender _commandSender;
    private readonly IClock _tickClock;

    private readonly ClientTickSyncChannel _tickSyncChannel;

    private readonly ClientTickCoordinator _tickCoordinator;
    private ConnectionId _connectionId;
    private ulong _commandSequence;
    private bool _operationInProgress;

    private bool _disposed;
    public bool IsStarted =>
    !_disposed && _session.IsStarted;

    public ConnectionId ConnectionId =>
    _connectionId;

    public NetworkClientId LocalClientId
    {
        get
        {
            if (!IsStarted ||
                _disconnectRequested ||
                !_connectionId.IsValid)
            {
                return NetworkClientId.Invalid;
            }

            if (_session.Protocol is { } protocol &&
                protocol.TryGetPeer(
                    _connectionId,
                    out var peer) &&
                peer is { State: NetworkPeerState.Admitted })
            {
                return peer.ClientId;
            }

            return NetworkClientId.Invalid;
        }
    }

    public Exception? LastFault =>
        _replication.Fault ??
        _replicationChannel.LastFault;

    public Tick LastServerTick =>
        _replication.LastServerTick;

    public int ReplicaCount =>
        _replication.ReplicaCount;

    public int PendingReplicationPackets =>
        _replication.PendingPackets;

    public int PendingReplicationBytes =>
        _replication.PendingBytes;
    public NetworkConnectionFailureReason? LastConnectionFailure
    {
        get;
        private set;
    }
    public ClientComposition(
        INetworkTransport transport,
        World world,
        ReplayCommandRegistry commandRegistry,
        ClientCompositionOptions options,
        IClock? tickClock = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(commandRegistry);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Protocol);
        ArgumentNullException.ThrowIfNull(options.ReplicationRegistry);
        ArgumentNullException.ThrowIfNull(options.TickCoordinatorOptions);
        if (options.Protocol.Role != NetworkProtocolRole.Client)
        {
            throw new ArgumentException(
                "Client protocol role is required.",
                nameof(options));
        }

        NetworkSession? session = null;
        ClientReplicationService? replication = null;
        ClientReplicationChannel? replicationChannel = null;
        ClientTickSyncChannel? tickSyncChannel = null;
        try
        {
            session = new NetworkSession(
                transport,
                options.Protocol)
            {
                PollOptions = options.PollOptions
            };

            var entityMap = new NetworkEntityMap(world);

            var stateService = new ReplicationStateService(
                options.ReplicationRegistry);

            var entityService = new ReplicationEntityService(
                stateService);

            replication = new ClientReplicationService(
                world,
                entityMap,
                entityService,
                options.SerializationContext,
                options.ReplicationOptions,
                options.ReplicationLimits);

            replicationChannel = new ClientReplicationChannel(
                session,
                replication);

            var commandSender = new NetworkCommandSender(
                session,
                commandRegistry,
                options.CommandLimits);
            tickClock ??= new StopwatchClock();

            var tickCoordinator = new ClientTickCoordinator(
                tickClock,
                options.TickCoordinatorOptions);

            tickSyncChannel = new ClientTickSyncChannel(
                session,
                tickClock);
            _session = session;
            _entityMap = entityMap;
            _replication = replication;
            _replicationChannel = replicationChannel;
            _commandSender = commandSender; 
            _tickClock = tickClock;

            _tickCoordinator = tickCoordinator;

            _tickSyncChannel = tickSyncChannel;
            _session.ApplicationConnectionReady +=
                OnApplicationConnectionReady;

            _session.ConnectionFailed +=
                OnConnectionFailed;
        }
        catch
        {
            ReleaseAfterInitializationFailure(tickSyncChannel);
            ReleaseAfterInitializationFailure(replicationChannel);
            ReleaseAfterInitializationFailure(replication);
            ReleaseAfterInitializationFailure(session);

            if (session is null)
            {
                ReleaseAfterInitializationFailure(transport);
            }

            throw;
        }
    }
    private void OnConnectionFailed(
    NetworkConnection connection,
    NetworkConnectionFailureReason reason)
    {
        if (_disposed ||
            connection.Id != _connectionId)
        {
            return;
        }

        LastConnectionFailure = reason;
    }
    public bool SendCommand(
    Tick targetTick,
    ICommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        return SendCommands(
            targetTick,
            new ICommand[] { command });
    }

    public bool SendCommands(
    Tick targetTick,
    IReadOnlyList<ICommand> commands)
    {
        EnsureStarted();

        ArgumentNullException.ThrowIfNull(commands);

        if (targetTick.Value == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(targetTick));
        }

        if (commands.Count == 0)
        {
            throw new ArgumentException(
                "At least one command is required.",
                nameof(commands));
        }

        EnterOperation();

        try
        {
            if (!IsReady)
            {
                return false;
            }

            var sequence = checked(_commandSequence + 1);

            var envelope = new NetworkCommandEnvelope(
                sequence,
                targetTick,
                commands);

            if (!_commandSender.Send(
                    _connectionId,
                    envelope))
            {
                return false;
            }

            _commandSequence = sequence;

            return true;
        }
        finally
        {
            ExitOperation();
        }
    }

    public bool TryGetEntity(
    NetworkEntityId networkId,
    out EntityId entity)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _entityMap.TryGetEntity(
            networkId,
            out entity);
    }

    public bool TryGetNetworkId(
        EntityId entity,
        out NetworkEntityId networkId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _entityMap.TryGetNetworkId(
            entity,
            out networkId);
    }

    private void OnApplicationConnectionReady(
    NetworkConnection connection)
    {
        if (_disposed ||
            _disconnectRequested ||
            connection.Id != _connectionId)
        {
            return;
        }

        if (!_replicationChannel.TryBindAuthority(
                connection.Id))
        {
            throw new InvalidOperationException(
                "Failed to bind the authoritative connection.");
        }

        if (!_tickSyncChannel.TryBindAuthority(
                connection.Id))
        {
            _replicationChannel.Disconnect();

            throw new InvalidOperationException(
                "Failed to bind the simulation timing authority.");
        }
    }

    private void UpdateTickCoordination()
    {
        _tickSyncChannel.Update();

        if (_disconnectRequested ||
            LastConnectionFailure is not null ||
            !_connectionId.IsValid ||
            _tickSyncChannel.AuthorityConnection !=
                _connectionId ||
            _replicationChannel.AuthorityConnection !=
                _connectionId)
        {
            ResetTickCoordination();

            return;
        }

        if (_tickSyncChannel.LatestSample is { } sample)
        {
            _tickCoordinator.ObserveSample(sample);
        }

        if (_session.Protocol is { } protocol &&
            protocol.TryGetPeer(
                _connectionId,
                out var peer) &&
            peer?.RoundTripTime is { } roundTripTime)
        {
            _tickCoordinator.ObserveRoundTripTime(
                roundTripTime);
        }
    }

    private void ResetTickCoordination()
    {
        _tickSyncChannel.Reset();

        _tickCoordinator.Reset();
    }

    public void Start(
    NetworkListenEndpoint? endpoint = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_session.IsStarted)
        {
            throw new InvalidOperationException(
                "Client composition is already started.");
        }

        EnterOperation();

        try
        {
            try
            {
                _session.Start(endpoint);
                _tickClock.Start();
            }
            finally
            {
                ExitOperation();
            }
        }
        catch
        {
            ReleaseAfterInitializationFailure(this);

            throw;
        }
    }

    public ConnectionId Connect(NetworkEndpoint endpoint)
    {
        EnsureStarted();

        EnterOperation();

        try
        {
            if (_connectionId.IsValid)
            {
                throw new InvalidOperationException(
                    "Client composition already has a connection.");
            }
            ResetTickCoordination();
            var connection = _session.Connect(endpoint);

            _connectionId = connection.Id;

            _commandSequence = 0;

            LastConnectionFailure = null;

            _disconnectRequested = false;

            return _connectionId;
        }
        finally
        {
            ExitOperation();
        }
    }

    public void Update()
    {
        EnsureStarted();

        EnterOperation();

        try
        {
            _session.Update();

            _replicationChannel.Update();
            UpdateTickCoordination();
        }
        finally
        {
            try
            {
                SynchronizeConnectionState();
            }
            finally
            {
                ExitOperation();
            }
        }
    }

    public ClientCompositionState State
    {
        get
        {
            if (_disposed)
            {
                return ClientCompositionState.Disposed;
            }

            if (!_session.IsStarted)
            {
                return ClientCompositionState.Stopped;
            }
            if (_disconnectRequested)
            {
                return ClientCompositionState.Disconnecting;
            }

            if (LastConnectionFailure is not null ||
               _replication.Fault is not null ||
               (!_connectionId.IsValid &&
                _replicationChannel.LastFault is not null))
            {
                return ClientCompositionState.Faulted;
            }

            if (!_connectionId.IsValid)
            {
                return ClientCompositionState.Disconnected;
            }

            if (_replicationChannel.AuthorityConnection !=
                _connectionId)
            {
                return ClientCompositionState.Connecting;
            }

            if (!_replication.IsReady ||
                _replication.HasPendingSnapshotConfirmation)
            {
                return ClientCompositionState.Synchronizing;
            }

            return ClientCompositionState.Ready;
        }
    }

    public bool IsReady =>
        State == ClientCompositionState.Ready;

    public bool TryEstimateServerTick(out Tick tick)
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        tick = default;

        return IsStarted &&
            !_disconnectRequested &&
            _tickCoordinator.TryEstimateServerTick(
                out tick);
    }

    public bool TryGetTargetTick(out Tick targetTick)
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        targetTick = default;

        return IsReady &&
            _tickCoordinator.TryGetTargetTick(
                out targetTick);
    }

    public bool CanSendCommands =>
        TryGetTargetTick(out _);

    public bool SendCommand(ICommand command)
    {
        EnsureStarted();

        ArgumentNullException.ThrowIfNull(command);

        return TryGetTargetTick(out var targetTick) &&
            SendCommand(targetTick, command);
    }

    public bool SendCommands(
        IReadOnlyList<ICommand> commands)
    {
        EnsureStarted();

        ArgumentNullException.ThrowIfNull(commands);

        if (commands.Count == 0)
        {
            throw new ArgumentException(
                "At least one command is required.",
                nameof(commands));
        }

        return TryGetTargetTick(out var targetTick) &&
            SendCommands(targetTick, commands);
    }

    private static void ReleaseAfterInitializationFailure(
        IDisposable? resource)
    {
        try
        {
            resource?.Dispose();
        }
        catch
        {
            // Preserve the original initialization error.
        }
    }

    private void EnsureStarted()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_session.IsStarted)
        {
            throw new InvalidOperationException(
                "Client composition is not started.");
        }
    }

    private void EnterOperation()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_operationInProgress)
        {
            throw new InvalidOperationException(
                "Client composition operations are not reentrant.");
        }

        _operationInProgress = true;
    }

    private void ExitOperation()
    {
        _operationInProgress = false;
    }

    public void Disconnect()
    {
        EnsureStarted();

        EnterOperation();

        try
        {
            if (!_connectionId.IsValid ||
                _disconnectRequested)
            {
                return;
            }

            _disconnectRequested = true;
            ResetTickCoordination();
            if (_replicationChannel.AuthorityConnection.IsValid)
            {
                _replicationChannel.Disconnect();
            }
            else
            {
                _session.Disconnect(_connectionId);
            }
        }
        finally
        {
            try
            {
                SynchronizeConnectionState();
            }
            finally
            {
                ExitOperation();
            }
        }
    }

    private void SynchronizeConnectionState()
    {
        if (!_connectionId.IsValid)
        {
            return;
        }

        if (_session.TryGetConnection(
                _connectionId,
                out _))
        {
            return;
        }
        ResetTickCoordination();
        _connectionId = default;

        _commandSequence = 0;

        _disconnectRequested = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_operationInProgress)
        {
            throw new InvalidOperationException(
                "Cannot dispose an active client composition operation.");
        }

        _disposed = true;

        _session.ApplicationConnectionReady -=
            OnApplicationConnectionReady;

        _session.ConnectionFailed -=
            OnConnectionFailed;

        List<Exception>? errors = null;

        void Release(IDisposable resource)
        {
            try
            {
                resource.Dispose();
            }
            catch (Exception exception)
            {
                (errors ??= new()).Add(exception);
            }
        }
        Release(_tickSyncChannel);

        _tickCoordinator.Reset();

        _tickClock.Stop();
        Release(_replicationChannel);

        Release(_replication);

        Release(_session);

        _connectionId = default;

        _commandSequence = 0;

        _disconnectRequested = false;

        if (errors is { Count: 1 })
        {
            ExceptionDispatchInfo
                .Capture(errors[0])
                .Throw();
        }

        if (errors is { Count: > 1 })
        {
            throw new AggregateException(
                "Client composition cleanup failed.",
                errors);
        }
    }
}