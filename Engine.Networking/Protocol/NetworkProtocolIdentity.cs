namespace Engine.Networking.Protocol;

public readonly record struct NetworkProtocolIdentity(
    uint ProtocolVersion,
    Guid ApplicationId,
    uint ApplicationProtocolVersion,
    uint SimulationVersion = 0)
{
    public const uint CurrentProtocolVersion = 2;

    public bool IsValid =>
        ProtocolVersion != 0 &&
        ApplicationId != Guid.Empty &&
        ApplicationProtocolVersion != 0 &&
        (ProtocolVersion >= 2 || SimulationVersion == 0);
}