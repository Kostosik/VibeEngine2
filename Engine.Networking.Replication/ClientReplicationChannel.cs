using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;

namespace Engine.Networking.Replication;

/// <summary>
/// Receives replication packets exclusively from
/// the explicitly selected authoritative connection.
/// </summary>
public sealed class ClientReplicationChannel : IDisposable
{
    public Exception? LastFault { get; private set; }
    private bool _disconnectPending;
    private readonly NetworkSession _session;

    private readonly ClientReplicationService _replication;

    private readonly ReplicationConfirmationSender
        _confirmationSender;

    private ConnectionId _authorityConnection;

    private bool _disposed;

    public ClientReplicationChannel(
        NetworkSession session,
        ClientReplicationService replication)
    {
        ArgumentNullException.ThrowIfNull(session);

        ArgumentNullException.ThrowIfNull(replication);

        if (session.Protocol?.Role !=
            NetworkProtocolRole.Client)
        {
            throw new ArgumentException(
                "Client replication requires a client protocol.",
                nameof(session));
        }

        _session = session;
        _session.ConnectionDisconnected +=
    OnConnectionDisconnected;
        _replication = replication;

        _confirmationSender = SendConfirmation;

        _session.PacketReceived += OnPacketReceived;
    }

    public ConnectionId AuthorityConnection =>
        _authorityConnection;

    public bool TryBindAuthority(
        ConnectionId connectionId)
    {
        EnsureNotDisposed();

        if (_authorityConnection.IsValid ||
            !IsAdmitted(connectionId))
        {
            return false;
        }

        _replication.Begin();
        LastFault = null;
        _authorityConnection = connectionId;

        return true;
    }
    private void OnConnectionDisconnected(
    NetworkConnection connection)
    {
        if (_disposed ||
            connection.Id != _authorityConnection)
        {
            return;
        }

        _disconnectPending = true;
    }

    private void DisconnectCore(
    bool closeConnection)
    {
        var connectionId = _authorityConnection;

        _authorityConnection = default;

        _disconnectPending = false;
        if (_replication.Fault is { } fault)
        {
            LastFault = fault;
        }
        try
        {
            _replication.Disconnect();
        }
        finally
        {
            if (closeConnection &&
                connectionId.IsValid &&
                _session.IsStarted &&
                _session.TryGetConnection(
                    connectionId,
                    out _))
            {
                _session.Disconnect(connectionId);
            }
        }
    }

    public void Disconnect()
    {
        EnsureNotDisposed();

        DisconnectCore(closeConnection: true);
    }

    public int Update()
    {
        EnsureNotDisposed();

        if (_disconnectPending)
        {
            DisconnectCore(closeConnection: false);

            return 0;
        }

        if (!_authorityConnection.IsValid)
        {
            return 0;
        }

        if (!IsAdmitted(_authorityConnection))
        {
            DisconnectCore(closeConnection: true);

            return 0;
        }

        var processed = _replication.Update();

        if (_replication.State ==
            ClientReplicationState.Faulted)
        {
            DisconnectCore(closeConnection: true);

            return processed;
        }
        if (_disconnectPending)
        {
            DisconnectCore(closeConnection: false);

            return processed;
        }
        if (_replication.HasPendingSnapshotConfirmation)
        {
            try
            {
                _replication.TrySendSnapshotConfirmation(
                    _confirmationSender);
            }
            catch
            {
                DisconnectCore(closeConnection: true);

                throw;
            }
        }

        if (_replication.State ==
            ClientReplicationState.Faulted)
        {
            DisconnectCore(closeConnection: true);
        }

        return processed;
    }

    private bool IsAdmitted(
        ConnectionId connectionId)
    {
        return connectionId.IsValid &&
            _session.TryGetConnection(
                connectionId,
                out var connection) &&
            connection is not null &&
            _session.Protocol is { } protocol &&
            protocol.TryGetPeer(
                connectionId,
                out var peer) &&
            peer is not null &&
            peer.State == NetworkPeerState.Admitted &&
            peer.ClientId.IsValid;
    }

    private void OnPacketReceived(
        ConnectionId connectionId,
        NetworkPacket packet)
    {
        if (_disposed ||
            _disconnectPending ||
            !_authorityConnection.IsValid ||
            connectionId != _authorityConnection ||
            packet.Id !=
                ReplicationStreamProtocol.EnvelopePacketId ||
            packet.Channel != NetworkChannel.Reliable ||
            !IsAdmitted(connectionId))
        {
            return;
        }

        _replication.EnqueuePacket(
            packet.Payload.Span);
    }

    private bool SendConfirmation(
        ReadOnlyMemory<byte> payload)
    {
        if (_disposed ||
            _disconnectPending ||
            !IsAdmitted(_authorityConnection))
        {
            return false;
        }

        return _session.Send(
            _authorityConnection,
            new NetworkPacket(
                ReplicationStreamProtocol.EnvelopePacketId,
                NetworkChannel.Reliable,
                payload));
    }

    private void EnsureNotDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _session.PacketReceived -=
            OnPacketReceived;

        _session.ConnectionDisconnected -=
            OnConnectionDisconnected;

        DisconnectCore(closeConnection: false);
    }
}