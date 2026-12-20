namespace Engine.Networking.Transport;

public sealed class LoopbackTransportOptions
{
    public int MaximumConnections { get; init; } = 64;

    public int MaximumPayloadSizeBytes { get; init; } = 64 * 1024;

    public int ReceiveQueueCapacity { get; init; } = 256;

    public int MaximumReceiveQueueBytes { get; init; } = 1024 * 1024;

    public int MaximumTotalReceiveQueueBytes { get; init; } = 16 * 1024 * 1024;

    internal void Validate()
    {
        if (MaximumConnections <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumConnections));
        if (MaximumPayloadSizeBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumPayloadSizeBytes));
        if (ReceiveQueueCapacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(ReceiveQueueCapacity));
        if (MaximumReceiveQueueBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumReceiveQueueBytes));
        if (MaximumTotalReceiveQueueBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumTotalReceiveQueueBytes));
    }
}
