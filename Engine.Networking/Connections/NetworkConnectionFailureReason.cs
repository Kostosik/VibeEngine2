namespace Engine.Networking.Connections;

public enum NetworkConnectionFailureReason : byte
{
    Refused = 0,
    TimedOut = 1,
    TransportError = 2,
    Unknown = 255
}