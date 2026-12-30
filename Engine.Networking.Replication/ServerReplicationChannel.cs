using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;

namespace Engine.Networking.Replication;

/// <summary>
/// Connects authoritative replication to an admitted
/// server network session.
/// Used on the owning application thread.
/// </summary>
public sealed class ServerReplicationChannel : IDisposable
{
    private readonly HashSet<ConnectionId>
    _disconnectedPeers = new();
    private readonly NetworkSession _session;

    private readonly ServerReplicationService _replication;

    private readonly Func<ConnectionId, ulong>
        _resolveBindingVersion;
    private readonly HashSet<ConnectionId>
    _registeredPeers = new();

    private readonly List<ConnectionId>
        _pendingRemovals = new();
    private readonly ReplicationPacketSender _sender;

    private readonly List<ReplicationPeerFault>
        _pendingFaults = new();

    private bool _updating;
    private bool _disposed;

    /// <summary>
    /// Reports each removed faulted replication peer once, with its
    /// original fault reason. Raised during Update on the owning thread,
    /// after peer cleanup and any associated disconnect request.
    /// Observer exceptions are isolated; observers must not reenter
    /// channel operations. Ordinary disconnect and disposal do not
    /// themselves produce a fault notification.
    /// </summary>
    public event Action<ReplicationPeerFault>? PeerFaulted;

    public ServerReplicationChannel(
        NetworkSession session,
        ServerReplicationService replication,
        Func<ConnectionId, ulong> resolveBindingVersion)
    {
        ArgumentNullException.ThrowIfNull(session);

        ArgumentNullException.ThrowIfNull(replication);

        ArgumentNullException.ThrowIfNull(
            resolveBindingVersion);

        if (session.Protocol?.Role !=
            NetworkProtocolRole.Server)
        {
            throw new ArgumentException(
                "Server replication requires a server protocol.",
                nameof(session));
        }

        _session = session;
        _session.ConnectionDisconnected +=
    OnConnectionDisconnected;
        _replication = replication;

        _resolveBindingVersion = resolveBindingVersion;

        _sender = SendPacket;

        _session.PacketReceived += OnPacketReceived;
    }

    public bool TryRegisterPeer(
        ConnectionId connectionId)
    {
        EnsureAvailable();

        if (!TryResolveBinding(
                connectionId,
                out var bindingVersion))
        {
            return false;
        }

        if (!_replication.TryAddPeer(
                connectionId,
                bindingVersion))
        {
            return false;
        }

        _registeredPeers.Add(connectionId);

        return true;
    }

    private void OnConnectionDisconnected(
        NetworkConnection connection)
    {
        if (_disposed ||
            !_registeredPeers.Contains(connection.Id))
        {
            return;
        }

        _disconnectedPeers.Add(connection.Id);
    }
    private void ProcessDisconnectedPeers()
    {
        foreach (var connectionId in _disconnectedPeers)
        {
            RemoveRegisteredPeer(connectionId);
        }

        _disconnectedPeers.Clear();
    }
    private void RemoveRegisteredPeer(
        ConnectionId connectionId)
    {
        if (!_registeredPeers.Contains(connectionId))
        {
            return;
        }

        // Read the primary reason while the replication state still exists.
        var faulted = _replication.TryGetPeerFaultReason(
            connectionId,
            out var reason);

        _replication.RemovePeer(connectionId);
        _registeredPeers.Remove(connectionId);

        if (faulted)
        {
            _pendingFaults.Add(
                new ReplicationPeerFault(connectionId, reason));
        }
    }

    private void ClosePeer(
        ConnectionId connectionId)
    {
        RemoveRegisteredPeer(connectionId);

        if (_session.IsStarted &&
            _session.TryGetConnection(
                connectionId,
                out _))
        {
            _session.Disconnect(connectionId);
        }
    }

    private void ProcessInvalidPeers()
    {
        ProcessDisconnectedPeers();
        _pendingRemovals.Clear();

        foreach (var connectionId in _registeredPeers)
        {
            if (!TryResolveBinding(
                    connectionId,
                    out var bindingVersion) ||
                !_replication.IsPeerBindingCurrent(
                    connectionId,
                    bindingVersion))
            {
                _pendingRemovals.Add(connectionId);
            }
        }

        try
        {
            foreach (var connectionId in _pendingRemovals)
            {
                ClosePeer(connectionId);
            }
        }
        finally
        {
            _pendingRemovals.Clear();
        }
    }

    public int Update()
    {
        EnsureAvailable();

        _updating = true;

        try
        {
            if (!_replication.IsWorldStateCurrent)
            {
                _replication.ResetAfterWorldRestore();
            }

            ProcessInvalidPeers();

            if (!_session.IsStarted)
            {
                return 0;
            }

            try
            {
                return _replication.Update(_sender);
            }
            finally
            {
                if (!_replication.IsWorldStateCurrent)
                {
                    _replication.ResetAfterWorldRestore();
                }

                ProcessInvalidPeers();
            }
        }
        finally
        {
            try
            {
                PublishPendingFaults();
            }
            finally
            {
                _pendingFaults.Clear();
                _updating = false;
            }
        }
    }

    private void PublishPendingFaults()
    {
        foreach (var fault in _pendingFaults)
        {
            if (PeerFaulted is not { } handlers)
            {
                continue;
            }

            foreach (Action<ReplicationPeerFault> handler
                     in handlers.GetInvocationList())
            {
                try
                {
                    handler(fault);
                }
                catch (Exception)
                {
                    // Diagnostic observers must not interrupt replication
                    // cleanup, other observers or the original failure.
                }
            }
        }
    }

    private bool TryResolveBinding(
        ConnectionId connectionId,
        out ulong bindingVersion)
    {
        bindingVersion = 0;
        if (_disconnectedPeers.Contains(connectionId))
        {
            return false;
        }
        if (!_session.TryGetConnection(
                connectionId,
                out var connection) ||
            connection is null)
        {
            return false;
        }

        if (_session.Protocol is not { } protocol ||
            !protocol.TryGetPeer(
                connectionId,
                out var peer) ||
            peer is null ||
            peer.State != NetworkPeerState.Admitted ||
            !peer.ClientId.IsValid)
        {
            return false;
        }

        bindingVersion =
            _resolveBindingVersion(connectionId);

        return bindingVersion != 0;
    }

    private void OnPacketReceived(
        ConnectionId connectionId,
        NetworkPacket packet)
    {
        if (_disposed ||
            packet.Id !=
                ReplicationStreamProtocol.EnvelopePacketId ||
            packet.Channel != NetworkChannel.Reliable ||
            !_replication.IsWorldStateCurrent)
        {
            return;
        }

        if (!TryResolveBinding(
                connectionId,
                out var bindingVersion))
        {
            return;
        }

        if (!_replication.IsPeerBindingCurrent(
                connectionId,
                bindingVersion))
        {
            return;
        }

        // SnapshotApplied contains only the envelope header.
        // Reject other payload sizes before deserialization.
        if (packet.Payload.Length !=
            ReplicationEnvelopeSerializer.HeaderSize)
        {
            return;
        }

        _replication.TryAcceptSnapshotConfirmation(
            connectionId,
            bindingVersion,
            packet.Payload.Span);
    }

    private bool SendPacket(
        ConnectionId connectionId,
        ReadOnlyMemory<byte> payload)
    {
        if (_disposed ||
            !TryResolveBinding(
                connectionId,
                out var bindingVersion))
        {
            return false;
        }

        if (!_replication.TryGetPeerBindingVersion(
                connectionId,
                out var registeredVersion) ||
            registeredVersion != bindingVersion)
        {
            return false;
        }

        return _session.Send(
            connectionId,
            new NetworkPacket(
                ReplicationStreamProtocol.EnvelopePacketId,
                NetworkChannel.Reliable,
                payload));
    }

    private void EnsureAvailable()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        if (_updating)
        {
            throw new InvalidOperationException(
                "Server replication channel operations are not reentrant.");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        EnsureAvailable();

        _disposed = true;
        PeerFaulted = null;

        _session.PacketReceived -=
            OnPacketReceived;

        _session.ConnectionDisconnected -=
            OnConnectionDisconnected;

        foreach (var connectionId in _registeredPeers)
        {
            _replication.RemovePeer(connectionId);
        }
        _disconnectedPeers.Clear();
        _registeredPeers.Clear();

        _pendingRemovals.Clear();
        _pendingFaults.Clear();
    }
}