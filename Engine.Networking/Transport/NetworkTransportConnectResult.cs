using Engine.Networking.Connections;

namespace Engine.Networking.Transport;

public readonly record struct NetworkTransportConnectResult(
    ConnectionId Connection,
    NetworkTransportConnectStatus Status,
    NetworkConnectionFailureReason? FailureReason = null);