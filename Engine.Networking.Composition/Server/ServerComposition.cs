using Engine.Core.Commands;
using Engine.Core.Replays;
using Engine.Core.Time;
using Engine.ECS;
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
using Engine.Networking.Transport;
using System.Runtime.ExceptionServices;

namespace Engine.Networking.Composition.Server;

/// <summary>
/// Coordinates authoritative multiplayer subsystems.
/// All operations must run on the owning application thread.
/// </summary>
public sealed class ServerComposition : IDisposable
{
    private bool _operationInProgress;
    private readonly NetworkSession _session;

    private readonly GameSession _gameSession;

    private readonly PeerMembershipAdapter _membership;

    private readonly ServerCommandIngress _ingress;

    private readonly NetworkCommandReceiver _receiver;

    private readonly NetworkIdentityMapSynchronizer
        _identitySynchronizer;

    private readonly ServerReplicationService _replication;

    private readonly ServerReplicationChannel _replicationChannel;

    private readonly ServerTickSyncChannel _tickSyncChannel;

    private readonly SimulationRate _simulationRate;

    private readonly int _maxFutureTicks;

    private readonly List<ConnectionId>
        _replicationCandidates = new();

    private readonly Tick _initialTick;

    private ulong _localSequence;

    private bool _disposed;

    /// <summary>
    /// Reports terminal replication faults during Update after peer
    /// replication cleanup. Observers run on the owning application
    /// thread; their exceptions do not interrupt composition operations.
    /// </summary>
    public event Action<ReplicationPeerFault>? PeerFaulted
    {
        add => _replicationChannel.PeerFaulted += value;
        remove => _replicationChannel.PeerFaulted -= value;
    }

    public int ReplicationPeerCount
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            return _replication.PeerCount;
        }
    }

    /// <summary>
    /// Reads a point-in-time replication metrics snapshot on the owning thread.
    /// </summary>
    public ServerReplicationMetrics GetReplicationMetrics()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return _replication.GetMetrics();
    }

    public ServerComposition(
        INetworkTransport transport,
        World world,
        CommandQueue commandQueue,
        ReplayCommandRegistry commandRegistry,
        ServerCompositionOptions options,
        IClock? tickClock = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(commandQueue);
        ArgumentNullException.ThrowIfNull(commandRegistry);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Protocol);
        ArgumentNullException.ThrowIfNull(options.AuthorizeCommand);
        ArgumentNullException.ThrowIfNull(options.ReplicationRegistry);

        if (options.Protocol.Role != NetworkProtocolRole.Server)
        {
            throw new ArgumentException(
                "Server protocol role is required.",
                nameof(options));
        }

        if (options.InitialTick.Value == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "Initial simulation tick must be greater than zero.");
        }
        ArgumentNullException.ThrowIfNull(options.TickSyncOptions);

        ArgumentNullException.ThrowIfNull(options.CommandIngressOptions);

        if (!options.SimulationRate.IsValid)
        {
            throw new ArgumentException(
                "Valid simulation rate is required.",
                nameof(options));
        }

        _simulationRate = options.SimulationRate;

        _maxFutureTicks = options.CommandIngressOptions.MaxFutureTicks;

        _initialTick = options.InitialTick;

        NetworkSession? session = null;
        GameSession? gameSession = null;
        PeerMembershipAdapter? membership = null;
        ServerCommandIngress? ingress = null;
        NetworkCommandReceiver? receiver = null;
        NetworkIdentityMapSynchronizer? synchronizer = null;
        ServerReplicationService? replication = null;
        ServerReplicationChannel? replicationChannel = null;

        try
        {
            session = new NetworkSession(
                transport,
                options.Protocol)
            {
                PollOptions = options.PollOptions
            };

            gameSession = new GameSession(world);

            if (options.CreateLocalParticipant)
            {
                LocalParticipant =
                    gameSession.AddLocalParticipant();
            }

            membership = new PeerMembershipAdapter(
                session,
                gameSession,
                options.AdmissionPolicy ?? (_ => true));

            ingress = new ServerCommandIngress(
                gameSession,
                membership,
                commandQueue,
                options.AuthorizeCommand,
                options.InitialTick,
                options.CommandIngressOptions);

            receiver = new NetworkCommandReceiver(
                session,
                membership,
                ingress,
                commandRegistry,
                options.CommandLimits,
                options.CommandRateLimits,
                canReceiveCommands: IsPeerReady);

            var entityMap = new NetworkEntityMap(world);

            var stateService = new ReplicationStateService(
                options.ReplicationRegistry);

            var authority = new FixedNetworkAuthority(
                options.ServerNode.Id,
                options.ServerNode.Id);

            synchronizer = new NetworkIdentityMapSynchronizer(
                world,
                entityMap,
                authority);

            replication = new ServerReplicationService(
                world,
                entityMap,
                stateService,
                options.SerializationContext,
                options.ReplicationOptions,
                options.ReplicationLimits);

            _session = session;
            _gameSession = gameSession;
            _membership = membership;
            _ingress = ingress;
            _receiver = receiver;
            _identitySynchronizer = synchronizer;
            _replication = replication;

            replicationChannel = new ServerReplicationChannel(
                session,
                replication,
                ResolveBindingVersion);

            _replicationChannel = replicationChannel;
            _tickSyncChannel = new ServerTickSyncChannel(
                session,
                options.TickSyncOptions,
                tickClock);
        }
        catch
        {
            ReleaseAfterInitializationFailure(receiver);
            ReleaseAfterInitializationFailure(ingress);

            ReleaseAfterInitializationFailure(replicationChannel);
            ReleaseAfterInitializationFailure(replication);
            ReleaseAfterInitializationFailure(synchronizer);

            ReleaseAfterInitializationFailure(session);
            ReleaseAfterInitializationFailure(membership);
            ReleaseAfterInitializationFailure(gameSession);

            if (session is null)
            {
                ReleaseAfterInitializationFailure(transport);
            }

            throw;
        }
    }

    public bool IsStarted =>
    !_disposed && _session.IsStarted;

    public GameSession Membership => _gameSession;

    public GameSessionParticipant? LocalParticipant { get; }

    public NetworkPeerProtocol Protocol => _session.Protocol!;

    public Tick NextTick => _ingress.NextTick;

    public void Start(NetworkListenEndpoint? endpoint = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_session.IsStarted)
        {
            throw new InvalidOperationException(
                "Server composition is already started.");
        }

        EnterOperation();

        try
        {
            try
            {
                _identitySynchronizer.Reconcile();

                _replication.CaptureCompletedState(
                    new Tick(_initialTick.Value - 1));

                _session.Start(endpoint);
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

    public bool IsPeerReady(ConnectionId connectionId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_session.IsStarted ||
            !_replication.IsWorldStateCurrent)
        {
            return false;
        }

        var bindingVersion = ResolveBindingVersion(connectionId);

        return bindingVersion != 0 &&
            _replication.IsPeerBindingCurrent(
                connectionId,
                bindingVersion) &&
            _replication.TryGetPeerState(
                connectionId,
                out var state) &&
            state == ServerReplicationPeerState.Ready;
    }

    private ulong ResolveBindingVersion(
        ConnectionId connectionId)
    {
        return _membership.TryGetParticipant(
            connectionId,
            out var participant)
                ? participant!.BindingVersion
                : 0;
    }

    public bool TryGetReplicationPeerState(
    ConnectionId connectionId,
    out ServerReplicationPeerState state)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        state = default;

        if (!_session.IsStarted ||
            !_replication.IsWorldStateCurrent)
        {
            return false;
        }

        var bindingVersion = ResolveBindingVersion(connectionId);

        return bindingVersion != 0 &&
            _replication.TryGetPeerBindingVersion(
                connectionId,
                out var registeredVersion) &&
            registeredVersion == bindingVersion &&
            _replication.TryGetPeerState(
                connectionId,
                out state);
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

    public void Update()
    {
        EnsureStarted();

        EnterOperation();

        try
        {
            _session.Update();

            _membership.ProcessPendingAdmissions();

            RegisterReplicationPeers();

            _tickSyncChannel.Update(
                _ingress.NextTick,
                _simulationRate.TicksPerSecond,
                _maxFutureTicks);

            _replicationChannel.Update();
        }
        finally
        {
            ExitOperation();
        }
    }

    public void ProcessCommands(Tick tick)
    {
        EnsureStarted();

        EnterOperation();

        try
        {
            _ingress.ProcessTick(tick);
        }
        finally
        {
            ExitOperation();
        }
    }

    private void EnterOperation()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_operationInProgress)
        {
            throw new InvalidOperationException(
                "Server composition operations are not reentrant.");
        }

        _operationInProgress = true;
    }

    private void ExitOperation()
    {
        _operationInProgress = false;
    }

    public CommandSubmissionResult SubmitLocalCommand(
    ICommand command)
    {
        EnsureStarted();
        if (_operationInProgress)
        {
            throw new InvalidOperationException(
                "Cannot submit local commands during a composition operation.");
        }
        ArgumentNullException.ThrowIfNull(command);

        if (LocalParticipant is not { IsActive: true } participant)
        {
            return CommandSubmissionResult.ParticipantInactive;
        }

        var sequence = checked(_localSequence + 1);

        var envelope = new NetworkCommandEnvelope(
            sequence,
            _ingress.NextTick,
            new ICommand[] { command });

        var result = _ingress.SubmitLocal(
            participant.Id,
            envelope);

        if (result == CommandSubmissionResult.Accepted)
        {
            _localSequence = sequence;
        }

        return result;
    }

    public void PublishCompletedState(Tick tick)
    {
        EnsureStarted();

        EnterOperation();

        try
        {
            if (tick.Value != _ingress.NextTick.Value - 1)
            {
                throw new InvalidOperationException(
                    "Replication requires a completed simulation tick.");
            }

            if (!_replication.IsWorldStateCurrent)
            {
                _replication.ResetAfterWorldRestore();
            }

            _identitySynchronizer.Reconcile();

            _replication.CaptureCompletedState(tick);
        }
        finally
        {
            ExitOperation();
        }
    }

    private void EnsureStarted()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!_session.IsStarted)
        {
            throw new InvalidOperationException(
                "Server composition is not started.");
        }
    }

    private void RegisterReplicationPeers()
    {
        if (!_replication.IsWorldStateCurrent)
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

                if (ResolveBindingVersion(peer.ConnectionId) == 0)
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

            foreach (var connectionId in _replicationCandidates)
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

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        if (_operationInProgress)
        {
            throw new InvalidOperationException(
                "Cannot dispose an active server composition operation.");
        }
        _disposed = true;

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

        Release(_receiver);
        Release(_ingress);

        Release(_replicationChannel);
        Release(_replication);
        Release(_identitySynchronizer);

        Release(_session);
        Release(_membership);
        Release(_gameSession);

        _replicationCandidates.Clear();

        if (errors is { Count: 1 })
        {
            ExceptionDispatchInfo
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