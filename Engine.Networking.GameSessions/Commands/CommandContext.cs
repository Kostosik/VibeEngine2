using Engine.Core.Time;
using Engine.Networking.GameSessions.Participants;

namespace Engine.Networking.GameSessions.Commands;

/// <summary>
/// Server-resolved identity and scheduling information
/// associated with an accepted game command.
/// </summary>
public readonly record struct CommandContext(
    ParticipantId ParticipantId,
    ulong BindingVersion,
    ulong Sequence,
    Tick TargetTick);