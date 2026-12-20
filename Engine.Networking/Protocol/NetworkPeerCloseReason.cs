namespace Engine.Networking.Protocol;

public enum NetworkPeerCloseReason : byte
{
    LocalDisconnect = 1,
    RemoteDisconnect = 2,
    TransportDisconnected = 3,
    AdmissionRejected = 4,
    HandshakeTimeout = 5,
    HeartbeatTimeout = 6,
    ProtocolViolation = 7,
    SessionStopped = 8,
    InternalError = 9
}
