namespace Engine.Networking.GameSessions.Commands;

public enum CommandSubmissionResult : byte
{
    InvalidEnvelope = 0,

    Accepted,

    ParticipantNotFound,
    ParticipantInactive,
    InvalidParticipantKind,

    InvalidSequence,
    DuplicateOrOutOfOrder,

    TickTooOld,
    TickTooFarAhead,

    BatchLimitExceeded,

    ParticipantQueueFull,
    SessionQueueFull,

    ParticipantTickLimitExceeded,
    SessionTickLimitExceeded
}