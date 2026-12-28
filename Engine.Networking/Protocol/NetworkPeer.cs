using Engine.Networking.Connections;

namespace Engine.Networking.Protocol;

public sealed class NetworkPeer
{
    internal NetworkPeer(
        NetworkConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        Connection = connection;
        State = NetworkPeerState.Negotiating;
    }

    public NetworkConnection Connection { get; }

    public ConnectionId ConnectionId =>
        Connection.Id;

    public NetworkPeerState State { get; internal set; }

    // A reserved identity is not visible as an active client until admitted.
    internal NetworkClientId ReservedClientId { get; set; }

    // Needed only while the server is awaiting the admission acknowledgment.
    internal ProtocolMessage.ClientHello? PendingHello { get; set; }

    public NetworkClientId ClientId =>
        State == NetworkPeerState.Admitted
            ? ReservedClientId
            : NetworkClientId.Invalid;

    public NetworkAdmissionReason? AdmissionReason { get; internal set; }

    public NetworkPeerCloseReason? CloseReason { get; internal set; }

    // The reason reported by the remote peer is informational, not authoritative.
    public NetworkPeerCloseReason? RemoteCloseReason { get; internal set; }
    /// <summary>
    /// Last measured heartbeat round-trip time.
    /// Null until the first matching Pong is received.
    /// </summary>
    public TimeSpan? RoundTripTime { get; internal set; }
    internal TimeSpan HandshakeStartedAt { get; set; }

    internal TimeSpan CloseStartedAt { get; set; }

    internal bool AwaitingCloseAck { get; set; }

    internal TimeSpan LastHeartbeatConfirmedAt { get; set; }

    internal TimeSpan LastPingAttemptAt { get; set; }

    internal ulong OutstandingPing { get; set; }

    // A compliant remote peer has only one outstanding Ping.
    internal ulong PendingPong { get; set; }

    internal ulong NextPingSequence { get; set; } = 1;
}
