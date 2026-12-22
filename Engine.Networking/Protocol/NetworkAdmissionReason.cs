namespace Engine.Networking.Protocol;

public enum NetworkAdmissionReason : byte
{
    None = 0,
    ProtocolVersionMismatch = 1,
    ApplicationMismatch = 2,
    ApplicationVersionMismatch = 3,
    ServerFull = 4,
    AdmissionDenied = 5,
    InvalidHandshake = 6,
    ProtocolViolation = 7,
    InternalError = 8,
    SimulationVersionMismatch = 9
}
