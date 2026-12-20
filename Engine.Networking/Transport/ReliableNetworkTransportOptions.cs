namespace Engine.Networking.Transport;

public sealed class ReliableNetworkTransportOptions
{
    // Maximum sequence distance from the oldest unacknowledged send.
    public int SendWindowSize { get; init; } = 64;

    // Maximum number and sequence distance of future packets.
    public int ReorderWindowSize { get; init; } = 64;

    // Maximum packets ready for delivery per connection (both channels).
    public int ReceiveQueueCapacity { get; init; } = 64;

    internal void Validate()
    {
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
