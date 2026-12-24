namespace Engine.Networking.GameSessions.Participants;

public readonly record struct ParticipantId(
    ulong Value)
{
    public bool IsValid =>
        Value != 0;

    public static ParticipantId Invalid =>
        default;
}