namespace Engine.Networking.GameSessions.Commands;

public sealed class ServerCommandIngressOptions
{
    public int MaxCommandsPerBatch { get; init; } = 32;

    public int MaxFutureTicks { get; init; } = 8;

    public int MaxPendingCommandsPerParticipant { get; init; } = 128;

    public int MaxPendingCommands { get; init; } = 8192;

    public int MaxCommandsPerParticipantPerTick { get; init; } = 32;

    public int MaxCommandsPerTick { get; init; } = 1024;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxCommandsPerBatch);

        ArgumentOutOfRangeException.ThrowIfNegative(
            MaxFutureTicks);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxPendingCommandsPerParticipant);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxPendingCommands);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxCommandsPerParticipantPerTick);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxCommandsPerTick);

        if (MaxFutureTicks == int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaxFutureTicks));
        }

        if (MaxPendingCommandsPerParticipant > MaxPendingCommands)
        {
            throw new ArgumentException(
                "Participant pending command limit exceeds " +
                "the session pending command limit.");
        }

        if (MaxCommandsPerParticipantPerTick > MaxCommandsPerTick)
        {
            throw new ArgumentException(
                "Participant tick command limit exceeds " +
                "the session tick command limit.");
        }

        if (MaxCommandsPerParticipantPerTick >
            MaxPendingCommandsPerParticipant)
        {
            throw new ArgumentException(
                "Participant tick command limit exceeds " +
                "the participant pending command limit.");
        }

        if (MaxCommandsPerTick > MaxPendingCommands)
        {
            throw new ArgumentException(
                "Session tick command limit exceeds " +
                "the session pending command limit.");
        }

        if (MaxCommandsPerBatch >
            MaxCommandsPerParticipantPerTick)
        {
            throw new ArgumentException(
                "Batch command limit exceeds " +
                "the participant tick command limit.");
        }
    }
}