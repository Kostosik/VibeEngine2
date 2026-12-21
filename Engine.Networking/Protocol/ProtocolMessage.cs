namespace Engine.Networking.Protocol;

// Engine-owned control messages. They are never dispatched to game handlers.
internal abstract record ProtocolMessage
{
    internal sealed record ClientHello(
        NetworkProtocolIdentity Identity,
        ReadOnlyMemory<byte> AdmissionData) : ProtocolMessage;

    internal sealed record AdmissionAccepted(
        NetworkProtocolIdentity Identity,
        NetworkClientId ClientId) : ProtocolMessage;

    internal sealed record AdmissionAck(
        NetworkClientId ClientId) : ProtocolMessage;

    internal sealed record AdmissionRejected(
        NetworkAdmissionReason Reason) : ProtocolMessage;

    internal sealed record Ping(
        ulong Sequence) : ProtocolMessage;

    internal sealed record Pong(
        ulong Sequence) : ProtocolMessage;

    internal sealed record Close(
        NetworkPeerCloseReason Reason) : ProtocolMessage;

    // Also acknowledges an AdmissionRejected terminal message.
    internal sealed record CloseAck : ProtocolMessage;
}
