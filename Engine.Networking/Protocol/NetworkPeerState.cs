namespace Engine.Networking.Protocol;

public enum NetworkPeerState : byte
{
    Negotiating = 0,
    AwaitingConfirmation = 1,
    Admitted = 2,
    Closing = 3,
    Closed = 4
}
