namespace Engine.Networking.Transport;

public sealed class WebSocketTransportOptions
{
    public int MaximumConnections { get; init; } = 64;

    public int SendQueueCapacity { get; init; } = 8;

    public int ReceiveQueueCapacity { get; init; } = 8;

    // Includes the two-byte PacketId header.
    public int MaximumMessageSizeBytes { get; init; } = 64 * 1024;

    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(15);

    public TimeSpan CloseTimeout { get; init; } = TimeSpan.FromSeconds(2);

    internal void Validate()
    {
        if (MaximumConnections <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaximumConnections));
        }

        if (SendQueueCapacity <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(SendQueueCapacity));
        }

        if (ReceiveQueueCapacity <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ReceiveQueueCapacity));
        }

        if (MaximumMessageSizeBytes < sizeof(ushort))
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaximumMessageSizeBytes),
                "Maximum message size must include at least the PacketId header.");
        }

        if (ConnectTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ConnectTimeout));
        }

        if (CloseTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(CloseTimeout));
        }
    }
}
