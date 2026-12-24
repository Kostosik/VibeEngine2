namespace Engine.Networking.Simulation;

public sealed class NetworkCommandLimits
{
    public int MaxPayloadBytes { get; init; } = 16 * 1024;

    public int MaxCommandsPerBatch { get; init; } = 32;

    internal void Validate()
    {
        if (MaxPayloadBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaxPayloadBytes));
        }

        if (MaxCommandsPerBatch <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaxCommandsPerBatch));
        }
    }
}