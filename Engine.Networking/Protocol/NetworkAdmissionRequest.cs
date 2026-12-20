using Engine.Networking.Connections;

namespace Engine.Networking.Protocol;

public readonly record struct NetworkAdmissionRequest(
    NetworkConnection Connection,
    NetworkProtocolIdentity Identity,
    ReadOnlyMemory<byte> AdmissionData);
