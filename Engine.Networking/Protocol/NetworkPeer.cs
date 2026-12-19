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
}
