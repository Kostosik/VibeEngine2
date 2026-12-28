using Engine.Core.Time;
using Engine.Networking.Connections;
using Engine.Networking.Packets;

namespace Engine.Networking.Protocol;

/// <summary>
/// Tracks protocol admission independently of transport connection state.
/// All mutations and callbacks run in the owning session's polling context.
/// </summary>
public sealed class NetworkPeerProtocol
{
    private readonly NetworkProtocolOptions _options;
    private readonly ReadOnlyMemory<byte> _admissionData;
    private readonly Func<ConnectionId, NetworkPacket, bool> _sendControl;
    private readonly Action<ConnectionId> _disconnectTransport;
    private readonly IClock _clock;
    private readonly List<NetworkPeer> _pollingPeers = new();

    private readonly Dictionary<ConnectionId, NetworkPeer> _peers = new();
    private readonly Dictionary<NetworkClientId, NetworkPeer> _admitted = new();

    // Never reset this counter when connections close.
    private ulong _nextClientId = 1;

    internal NetworkPeerProtocol(
        NetworkProtocolOptions options,
        Func<ConnectionId, NetworkPacket, bool> sendControl,
        Action<ConnectionId> disconnectTransport,
        IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sendControl);
        ArgumentNullException.ThrowIfNull(disconnectTransport);

        options.Validate();

        _options = options;
        _admissionData = options.AdmissionData.ToArray();
        _sendControl = sendControl;
        _disconnectTransport = disconnectTransport;
        _clock = clock ?? new StopwatchClock();
    }

    internal void Start() => _clock.Start();

    internal void Stop() => _clock.Stop();

    // Deadlines are checked in the session pump, before incoming packets.
    // The snapshot allows callbacks to disconnect peers or stop the session.
    internal void Update()
    {
        _pollingPeers.AddRange(_peers.Values);

        try
        {
            foreach (var peer in _pollingPeers)
            {
                if (!IsTracked(peer))
                {
                    continue;
                }

                var now = _clock.Elapsed;

                switch (peer.State)
                {
                    case NetworkPeerState.Negotiating:
                    case NetworkPeerState.AwaitingConfirmation:
                        if (now - peer.HandshakeStartedAt >= _options.HandshakeTimeout)
                        {
                            Abort(peer, NetworkPeerCloseReason.HandshakeTimeout);
                        }
                        break;

                    case NetworkPeerState.Admitted:
                        UpdateHeartbeat(peer, now);
                        break;

                    case NetworkPeerState.Closing:
                        if (now - peer.CloseStartedAt >= _options.GracefulCloseTimeout)
                        {
                            DisconnectAndFinish(peer);
                        }
                        break;
                }
            }
        }
        finally
        {
            _pollingPeers.Clear();
        }
    }

    internal bool RequestDisconnect(ConnectionId connection)
    {
        if (!_peers.TryGetValue(connection, out var peer) ||
            peer.State is NetworkPeerState.Closing or NetworkPeerState.Closed)
        {
            return false;
        }

        BeginGracefulClose(peer, NetworkPeerCloseReason.LocalDisconnect);
        return true;
    }

    public NetworkProtocolRole Role => _options.Role;
    public NetworkProtocolIdentity Identity =>
    _options.Identity;
    public IReadOnlyCollection<NetworkPeer> Peers => _peers.Values;

    public event Action<NetworkPeer>? PeerAdmitted;

    public event Action<NetworkPeer, NetworkAdmissionReason>? PeerRejected;

    // The ID is passed explicitly because it has already been revoked.
    public event Action<NetworkPeer, NetworkClientId>? PeerLeft;

    public event Action<NetworkPeer, NetworkPeerCloseReason>? PeerClosed;

    public bool TryGetPeer(
        ConnectionId connection,
        out NetworkPeer? peer) =>
        _peers.TryGetValue(connection, out peer);

    public bool TryGetClientId(
        ConnectionId connection,
        out NetworkClientId clientId)
    {
        if (_peers.TryGetValue(connection, out var peer) &&
            peer.ClientId.IsValid)
        {
            clientId = peer.ClientId;
            return true;
        }

        clientId = NetworkClientId.Invalid;
        return false;
    }

    public bool TryGetConnectionId(
        NetworkClientId clientId,
        out ConnectionId connection)
    {
        if (_admitted.TryGetValue(clientId, out var peer))
        {
            connection = peer.ConnectionId;
            return true;
        }

        connection = ConnectionId.Invalid;
        return false;
    }

    internal void OnTransportConnected(NetworkConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        if (connection.State != NetworkConnectionState.Connected)
        {
            throw new ArgumentException(
                "A protocol peer requires an established transport connection.",
                nameof(connection));
        }

        if (_peers.ContainsKey(connection.Id))
        {
            return;
        }

        var expectedDirection = Role == NetworkProtocolRole.Server
            ? NetworkConnectionDirection.Inbound
            : NetworkConnectionDirection.Outbound;

        if (connection.Direction != expectedDirection ||
            (Role == NetworkProtocolRole.Client && _peers.Count != 0) ||
            (Role == NetworkProtocolRole.Server &&
                _peers.Count - _admitted.Count >= _options.MaxPendingPeers))
        {
            // Do not allocate more protocol state when the pending limit is
            // exhausted. A structured reply cannot be guaranteed in this case.
            _disconnectTransport(connection.Id);
            return;
        }

        // Direct controller tests may establish peers without starting a session.
        if (!_clock.IsRunning)
        {
            _clock.Start();
        }

        var peer = new NetworkPeer(connection)
        {
            HandshakeStartedAt = _clock.Elapsed
        };
        _peers.Add(connection.Id, peer);

        if (Role == NetworkProtocolRole.Client &&
            !Send(peer, new ProtocolMessage.ClientHello(
                _options.Identity,
                _admissionData)))
        {
            Abort(peer, NetworkPeerCloseReason.InternalError);
        }
    }

    // Returns true for all reserved control packets, even if invalid or stale.
    // Game packets are not dispatched by this controller.
    internal bool HandleControlPacket(
        ConnectionId connection,
        NetworkPacket packet)
    {
        if (packet.Id != ProtocolMessageSerializer.ControlPacketId)
        {
            return false;
        }

        if (!_peers.TryGetValue(connection, out var peer))
        {
            return true;
        }

        ProtocolMessage message;

        try
        {
            message = ProtocolMessageSerializer.ReadPacket(packet);
        }
        catch (InvalidDataException)
        {
            if (peer.State != NetworkPeerState.Closing)
            {
                FailProtocol(peer, NetworkAdmissionReason.InvalidHandshake);
            }

            return true;
        }

        if (peer.State == NetworkPeerState.Closing)
        {
            if (message is ProtocolMessage.CloseAck && peer.AwaitingCloseAck)
            {
                DisconnectAndFinish(peer);
            }
            else if (message is ProtocolMessage.Close close)
            {
                // Simultaneous close: acknowledge the remote close without
                // changing the first local reason or extending the deadline.
                HandleClose(peer, close);
            }

            return true;
        }

        switch (message)
        {
            case ProtocolMessage.ClientHello hello
                when Role == NetworkProtocolRole.Server:
                HandleHello(peer, hello);
                break;

            case ProtocolMessage.AdmissionAccepted accepted
                when Role == NetworkProtocolRole.Client:
                HandleAccepted(peer, accepted);
                break;

            case ProtocolMessage.AdmissionAck ack
                when Role == NetworkProtocolRole.Server:
                HandleAdmissionAck(peer, ack);
                break;

            case ProtocolMessage.AdmissionRejected rejected
                when Role == NetworkProtocolRole.Client:
                HandleRejected(peer, rejected.Reason);
                break;

            case ProtocolMessage.Ping ping
                when peer.State == NetworkPeerState.Admitted:
                // Keep at most one response across temporary backpressure.
                // A rejected send does not refresh either heartbeat deadline.
                peer.PendingPong = ping.Sequence;
                TrySendPendingPong(peer);
                break;

            case ProtocolMessage.Pong pong
                when peer.State == NetworkPeerState.Admitted:

                if (peer.OutstandingPing != 0 &&
                    peer.OutstandingPing == pong.Sequence)
                {
                    var now = _clock.Elapsed;

                    peer.RoundTripTime =
                        now - peer.LastPingAttemptAt;

                    peer.OutstandingPing = 0;

                    peer.LastHeartbeatConfirmedAt = now;

                    peer.LastPingAttemptAt = now;
                }

                break;

            case ProtocolMessage.Close close:
                HandleClose(peer, close);
                break;

            default:
                FailProtocol(peer, NetworkAdmissionReason.ProtocolViolation);
                break;
        }

        return true;
    }

    internal void OnTransportDisconnected(
        NetworkConnection connection,
        NetworkPeerCloseReason reason = NetworkPeerCloseReason.TransportDisconnected)
    {
        if (!_peers.TryGetValue(connection.Id, out var peer) ||
            !ReferenceEquals(peer.Connection, connection))
        {
            return;
        }

        var formerId = BeginClosing(peer, reason);

        try
        {
            RaiseLeft(peer, formerId);
        }
        finally
        {
            Finish(peer);
        }
    }

    private void HandleHello(
        NetworkPeer peer,
        ProtocolMessage.ClientHello hello)
    {
        if (peer.State == NetworkPeerState.AwaitingConfirmation)
        {
            if (peer.PendingHello is { } previous &&
                previous.Identity == hello.Identity &&
                previous.AdmissionData.Span.SequenceEqual(hello.AdmissionData.Span))
            {
                // The reliable channel already carries the original result.
                return;
            }

            Reject(peer, NetworkAdmissionReason.ProtocolViolation);
            return;
        }

        if (peer.State == NetworkPeerState.Admitted)
        {
            // A repeat with the same identity cannot change an active admission.
            // Admission data is no longer retained once admission completes.
            if (hello.Identity != _options.Identity)
            {
                FailProtocol(peer, NetworkAdmissionReason.ProtocolViolation);
            }

            return;
        }

        if (peer.State != NetworkPeerState.Negotiating)
        {
            FailProtocol(peer, NetworkAdmissionReason.ProtocolViolation);
            return;
        }

        var mismatch = CheckCompatibility(hello.Identity);
        if (mismatch != NetworkAdmissionReason.None)
        {
            Reject(peer, mismatch);
            return;
        }

        // Reservations count toward capacity before the client's confirmation.
        if (_peers.Values.Count(p => p.ReservedClientId.IsValid) >=
            _options.MaxAdmittedPeers)
        {
            Reject(peer, NetworkAdmissionReason.ServerFull);
            return;
        }

        NetworkAdmissionResult result;

        try
        {
            result = _options.AdmissionPolicy is { } policy
                ? policy(new NetworkAdmissionRequest(
                    peer.Connection,
                    hello.Identity,
                    hello.AdmissionData))
                : NetworkAdmissionResult.Accept();
        }
        catch (Exception)
        {
            // Do not disclose application exception information to the remote peer.
            result = NetworkAdmissionResult.Reject(NetworkAdmissionReason.InternalError);
        }

        // An application callback may have closed its transport connection.
        if (!IsTracked(peer) || peer.State != NetworkPeerState.Negotiating)
        {
            return;
        }

        if (_clock.Elapsed - peer.HandshakeStartedAt >= _options.HandshakeTimeout)
        {
            Abort(peer, NetworkPeerCloseReason.HandshakeTimeout);
            return;
        }

        if (!result.IsAccepted)
        {
            Reject(peer, result.Reason);
            return;
        }

        if (_nextClientId == 0)
        {
            Reject(peer, NetworkAdmissionReason.InternalError);
            return;
        }

        peer.ReservedClientId = new NetworkClientId(_nextClientId);
        _nextClientId = unchecked(_nextClientId + 1);
        peer.PendingHello = hello;
        peer.State = NetworkPeerState.AwaitingConfirmation;

        if (!Send(peer, new ProtocolMessage.AdmissionAccepted(
                _options.Identity, peer.ReservedClientId)))
        {
            Abort(peer, NetworkPeerCloseReason.InternalError);
        }
    }

    private void HandleAccepted(
        NetworkPeer peer,
        ProtocolMessage.AdmissionAccepted accepted)
    {
        if (accepted.Identity != _options.Identity)
        {
            FailProtocol(peer, NetworkAdmissionReason.ProtocolViolation);
            return;
        }

        if (peer.State == NetworkPeerState.Admitted &&
            peer.ClientId == accepted.ClientId)
        {
            return;
        }

        if (peer.State != NetworkPeerState.Negotiating)
        {
            FailProtocol(peer, NetworkAdmissionReason.ProtocolViolation);
            return;
        }

        peer.ReservedClientId = accepted.ClientId;
        peer.State = NetworkPeerState.AwaitingConfirmation;

        if (!Send(peer, new ProtocolMessage.AdmissionAck(accepted.ClientId)))
        {
            Abort(peer, NetworkPeerCloseReason.InternalError);
            return;
        }

        Admit(peer);
    }

    private void HandleAdmissionAck(
        NetworkPeer peer,
        ProtocolMessage.AdmissionAck ack)
    {
        if (peer.State == NetworkPeerState.Admitted &&
            peer.ClientId == ack.ClientId)
        {
            return;
        }

        if (peer.State != NetworkPeerState.AwaitingConfirmation ||
            peer.ReservedClientId != ack.ClientId)
        {
            FailProtocol(peer, NetworkAdmissionReason.ProtocolViolation);
            return;
        }

        Admit(peer);
    }

    private void Admit(NetworkPeer peer)
    {
        if (!IsTracked(peer) ||
            peer.State != NetworkPeerState.AwaitingConfirmation)
        {
            return;
        }

        _admitted.Add(peer.ReservedClientId, peer);

        peer.PendingHello = null;
        peer.AdmissionReason = NetworkAdmissionReason.None;
        peer.LastHeartbeatConfirmedAt = _clock.Elapsed;
        peer.LastPingAttemptAt = peer.LastHeartbeatConfirmedAt;
        peer.State = NetworkPeerState.Admitted;

        PeerAdmitted?.Invoke(peer);
    }

    private void UpdateHeartbeat(NetworkPeer peer, TimeSpan now)
    {
        // Only a matching response to our current Ping proves protocol liveness.
        // An unsent Ping also cannot postpone this deadline.
        if (now - peer.LastHeartbeatConfirmedAt >= _options.HeartbeatTimeout)
        {
            Abort(peer, NetworkPeerCloseReason.HeartbeatTimeout);
            return;
        }

        // Give a response priority over generating a new Ping, without
        // extending our own liveness deadline while the transport is full.
        if (!TrySendPendingPong(peer) ||
            peer.OutstandingPing != 0 ||
            now - peer.LastPingAttemptAt < _options.HeartbeatInterval)
        {
            return;
        }

        peer.LastPingAttemptAt = now;
        var sequence = peer.NextPingSequence;

        if (Send(peer, new ProtocolMessage.Ping(sequence)))
        {
            peer.OutstandingPing = sequence;
            peer.NextPingSequence = unchecked(sequence + 1);
            if (peer.NextPingSequence == 0)
            {
                peer.NextPingSequence = 1;
            }
        }
    }

    private bool TrySendPendingPong(NetworkPeer peer)
    {
        if (peer.PendingPong == 0)
        {
            return true;
        }

        if (!Send(peer, new ProtocolMessage.Pong(peer.PendingPong)))
        {
            return false;
        }

        peer.PendingPong = 0;
        return true;
    }

    private void BeginGracefulClose(
        NetworkPeer peer,
        NetworkPeerCloseReason reason)
    {
        var formerId = BeginClosing(peer, reason);
        peer.AwaitingCloseAck = true;
        SendClosingControl(peer, new ProtocolMessage.Close(reason), formerId);
    }

    private void HandleClose(NetworkPeer peer, ProtocolMessage.Close close)
    {
        peer.RemoteCloseReason ??= close.Reason;
        var alreadyClosing = peer.State == NetworkPeerState.Closing;
        var formerId = BeginClosing(peer, NetworkPeerCloseReason.RemoteDisconnect);

        if (!alreadyClosing)
        {
            peer.AwaitingCloseAck = false;
        }

        // The initiator closes after receiving the acknowledgment. Closing
        // here would drop queued acknowledgments on e.g. LoopbackTransport.
        SendClosingControl(peer, new ProtocolMessage.CloseAck(), formerId);
    }

    private NetworkAdmissionReason CheckCompatibility(
        NetworkProtocolIdentity identity)
    {
        if (identity.ProtocolVersion != _options.Identity.ProtocolVersion)
        {
            return NetworkAdmissionReason.ProtocolVersionMismatch;
        }

        if (identity.ApplicationId != _options.Identity.ApplicationId)
        {
            return NetworkAdmissionReason.ApplicationMismatch;
        }

        if (identity.ApplicationProtocolVersion !=
            _options.Identity.ApplicationProtocolVersion)
        {
            return NetworkAdmissionReason.ApplicationVersionMismatch;
        }
        if (identity.SimulationVersion !=
    _options.Identity.SimulationVersion)
        {
            return NetworkAdmissionReason.SimulationVersionMismatch;
        }
        return NetworkAdmissionReason.None;
    }

    private void FailProtocol(
        NetworkPeer peer,
        NetworkAdmissionReason reason)
    {
        if (Role == NetworkProtocolRole.Server &&
            peer.State is NetworkPeerState.Negotiating or
                NetworkPeerState.AwaitingConfirmation)
        {
            Reject(peer, reason);
            return;
        }

        Abort(peer, NetworkPeerCloseReason.ProtocolViolation);
    }

    private void Reject(
        NetworkPeer peer,
        NetworkAdmissionReason reason)
    {
        peer.AdmissionReason = reason;
        var formerId = BeginClosing(peer, NetworkPeerCloseReason.AdmissionRejected);
        peer.AwaitingCloseAck = true;

        SendClosingControl(
            peer,
            new ProtocolMessage.AdmissionRejected(reason),
            formerId,
            reason);
    }

    private void HandleRejected(
        NetworkPeer peer,
        NetworkAdmissionReason reason)
    {
        peer.AdmissionReason = reason;
        var formerId = BeginClosing(peer, NetworkPeerCloseReason.AdmissionRejected);

        SendClosingControl(
            peer,
            new ProtocolMessage.CloseAck(),
            formerId,
            reason);
    }

    private void SendClosingControl(
        NetworkPeer peer,
        ProtocolMessage message,
        NetworkClientId formerId,
        NetworkAdmissionReason? rejection = null)
    {
        var sent = false;

        try
        {
            try
            {
                sent = Send(peer, message);
            }
            finally
            {
                // Revocation has already happened. Notify consumers even when
                // the transport fails unexpectedly while sending the close.
                try
                {
                    RaiseLeft(peer, formerId);
                }
                finally
                {
                    if (rejection is { } reason)
                    {
                        PeerRejected?.Invoke(peer, reason);
                    }
                }
            }
        }
        finally
        {
            // A successful send awaits acknowledgment or the close deadline;
            // a failed send cannot complete an orderly close.
            if (!sent)
            {
                DisconnectAndFinish(peer);
            }
        }
    }

    private bool Send(
        NetworkPeer peer,
        ProtocolMessage message) =>
        _sendControl(peer.ConnectionId, ProtocolMessageSerializer.CreatePacket(message));

    private void Abort(
        NetworkPeer peer,
        NetworkPeerCloseReason reason)
    {
        var formerId = BeginClosing(peer, reason);

        try
        {
            RaiseLeft(peer, formerId);
        }
        finally
        {
            DisconnectAndFinish(peer);
        }
    }

    private NetworkClientId BeginClosing(
        NetworkPeer peer,
        NetworkPeerCloseReason reason)
    {
        if (peer.State is NetworkPeerState.Closing or NetworkPeerState.Closed)
        {
            return NetworkClientId.Invalid;
        }

        var formerId = peer.ClientId;

        if (formerId.IsValid)
        {
            _admitted.Remove(formerId);
        }

        peer.ReservedClientId = NetworkClientId.Invalid;
        peer.PendingHello = null;
        peer.OutstandingPing = 0;
        peer.PendingPong = 0;
        peer.RoundTripTime = null;
        peer.AwaitingCloseAck = false;
        peer.CloseStartedAt = _clock.Elapsed;
        peer.CloseReason = reason;
        peer.State = NetworkPeerState.Closing;

        return formerId;
    }

    private void RaiseLeft(
        NetworkPeer peer,
        NetworkClientId formerId)
    {
        if (formerId.IsValid)
        {
            PeerLeft?.Invoke(peer, formerId);
        }
    }

    private void DisconnectAndFinish(NetworkPeer peer)
    {
        if (!IsTracked(peer))
        {
            return;
        }

        try
        {
            _disconnectTransport(peer.ConnectionId);
        }
        finally
        {
            Finish(peer);
        }
    }

    private void Finish(NetworkPeer peer)
    {
        if (!IsTracked(peer))
        {
            return;
        }

        _peers.Remove(peer.ConnectionId);
        peer.State = NetworkPeerState.Closed;

        PeerClosed?.Invoke(peer, peer.CloseReason!.Value);
    }

    private bool IsTracked(NetworkPeer peer) =>
        _peers.TryGetValue(peer.ConnectionId, out var current) &&
        ReferenceEquals(current, peer);
}
