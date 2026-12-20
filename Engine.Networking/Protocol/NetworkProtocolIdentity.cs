namespace Engine.Networking.Protocol;

public readonly record struct NetworkProtocolIdentity(
    uint ProtocolVersion,
    Guid ApplicationId,
    uint ApplicationProtocolVersion)
{
    public const uint CurrentProtocolVersion = 1;

    public bool IsValid =>
        ProtocolVersion != 0 &&
        ApplicationId != Guid.Empty &&
        ApplicationProtocolVersion != 0;
}
