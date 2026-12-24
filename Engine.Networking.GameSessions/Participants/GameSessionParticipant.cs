using Engine.Networking.Protocol;

namespace Engine.Networking.GameSessions.Participants;

public sealed class GameSessionParticipant
{
    internal GameSessionParticipant(
        ParticipantId id,
        ParticipantKind kind,
        NetworkClientId clientId)
    {
        if (!id.IsValid)
        {
            throw new ArgumentException(
                "Participant ID must be valid.",
                nameof(id));
        }

        if (kind != ParticipantKind.Local &&
            kind != ParticipantKind.Remote)
        {
            throw new ArgumentOutOfRangeException(
                nameof(kind));
        }

        if (kind == ParticipantKind.Local &&
            clientId.IsValid)
        {
            throw new ArgumentException(
                "Local participant cannot have a network client ID.",
                nameof(clientId));
        }

        if (kind == ParticipantKind.Remote &&
            !clientId.IsValid)
        {
            throw new ArgumentException(
                "Remote participant requires a valid network client ID.",
                nameof(clientId));
        }

        Id = id;
        Kind = kind;
        ClientId = clientId;
        State = ParticipantState.Active;
    }

    public ulong BindingVersion { get; internal set; }

    public ParticipantId Id { get; }

    public ParticipantKind Kind { get; }

    public ParticipantState State { get; internal set; }

    public NetworkClientId ClientId { get; internal set; }

    public bool IsActive =>
        State == ParticipantState.Active;

    public bool IsLocal =>
        Kind == ParticipantKind.Local;

    public bool HasNetworkBinding =>
        State == ParticipantState.Active &&
        Kind == ParticipantKind.Remote &&
        ClientId.IsValid;
}