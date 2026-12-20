namespace Engine.Networking.Transport;

public sealed class UdpTransportOptions
{
    // Complete UDP payload, including the engine header. No engine fragmentation.
    public int MaximumDatagramSizeBytes { get; init; } = 1200;

    // Includes pending handshakes and connections awaiting disconnect notification.
    public int MaximumConnections { get; init; } = 128;

    // Maximum raw datagrams examined per session update or standalone poll.
    public int MaximumDatagramsPerPoll { get; init; } = 256;

    public int ReceiveQueueCapacity { get; init; } = 64;

    public int MaximumReceiveQueueBytes { get; init; } = 128 * 1024;

    public int MaximumTotalReceiveQueueBytes { get; init; } = 8 * 1024 * 1024;

    internal void Validate()
    {
        if (MaximumDatagramSizeBytes is < 20 or > 65507)
            throw new ArgumentOutOfRangeException(nameof(MaximumDatagramSizeBytes));
        if (MaximumConnections <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumConnections));
        if (MaximumDatagramsPerPoll <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumDatagramsPerPoll));
        if (ReceiveQueueCapacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(ReceiveQueueCapacity));
        if (MaximumReceiveQueueBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumReceiveQueueBytes));
        if (MaximumTotalReceiveQueueBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumTotalReceiveQueueBytes));
    }
}
