namespace Engine.Networking.Transport;

public sealed class ReliableNetworkTransportOptions
{
    // Maximum sequence distance from the oldest unacknowledged send.
    public int SendWindowSize { get; init; } = 64;

    // Maximum number and sequence distance of future packets.
    public int ReorderWindowSize { get; init; } = 64;

    // Maximum packets ready for delivery per connection (both channels).
    public int ReceiveQueueCapacity { get; init; } = 64;

    // Frames examined per session update or standalone receive, including invalid frames and ACKs.
    public int MaximumFramesPerPoll { get; init; } = 256;

    public int MaximumConnections { get; init; } = 64;

    // Application payload; the inner transport can impose a smaller limit.
    public int MaximumPayloadSizeBytes { get; init; } = 64 * 1024;

    // Includes the reliable data frame header.
    public int MaximumPendingSendBytes { get; init; } = 256 * 1024;

    public int MaximumTotalPendingSendBytes { get; init; } = 8 * 1024 * 1024;

    public int MaximumReorderBufferBytes { get; init; } = 256 * 1024;

    public int MaximumTotalReorderBufferBytes { get; init; } = 8 * 1024 * 1024;

    // Independent ready budget per connection so reorder data cannot prevent
    // the missing head from entering, or another peer from being delivered.
    public int MaximumReceiveQueueBytes { get; init; } = 256 * 1024;

    // Initial retry delay; subsequent attempts double it up to the maximum.
    public TimeSpan RetransmitInterval { get; init; } = TimeSpan.FromMilliseconds(100);

    public TimeSpan MaximumRetransmitInterval { get; init; } = TimeSpan.FromSeconds(1);

    // Retries after the initial successful send, including failed inner sends.
    public int MaximumRetransmitAttempts { get; init; } = 8;

    // Absolute pending lifetime, independently of the retry schedule.
    public TimeSpan ReliableDeliveryTimeout { get; init; } = TimeSpan.FromSeconds(10);

    internal void Validate()
    {
        if (RetransmitInterval <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(RetransmitInterval));
        if (MaximumRetransmitInterval < RetransmitInterval)
            throw new ArgumentOutOfRangeException(nameof(MaximumRetransmitInterval));
        if (MaximumRetransmitAttempts < 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumRetransmitAttempts));
        if (ReliableDeliveryTimeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(ReliableDeliveryTimeout));

        if (MaximumFramesPerPoll <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumFramesPerPoll));
        if (MaximumConnections <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumConnections));
        if (MaximumPayloadSizeBytes <= 0 || MaximumPayloadSizeBytes > int.MaxValue - 21)
            throw new ArgumentOutOfRangeException(nameof(MaximumPayloadSizeBytes));
        if (MaximumPendingSendBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumPendingSendBytes));
        if (MaximumTotalPendingSendBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumTotalPendingSendBytes));
        if (MaximumReorderBufferBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumReorderBufferBytes));
        if (MaximumTotalReorderBufferBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumTotalReorderBufferBytes));
        if (MaximumReceiveQueueBytes < MaximumPayloadSizeBytes)
            throw new ArgumentOutOfRangeException(nameof(MaximumReceiveQueueBytes),
                "The receive queue must fit at least one maximum-sized packet.");

        if (SendWindowSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(SendWindowSize));
        }

        if (ReorderWindowSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ReorderWindowSize));
        }

        if (ReceiveQueueCapacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ReceiveQueueCapacity));
        }
    }
}
