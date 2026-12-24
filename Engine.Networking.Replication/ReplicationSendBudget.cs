namespace Engine.Networking.Replication;

internal struct ReplicationSendBudget
{
    public ReplicationSendBudget(
        int packets,
        int bytes)
    {
        RemainingPackets = packets;

        RemainingBytes = bytes;
    }

    public int RemainingPackets { get; private set; }

    public int RemainingBytes { get; private set; }

    public bool CanSend(int size)
    {
        return RemainingPackets > 0 &&
            size > 0 &&
            size <= RemainingBytes;
    }

    public void Consume(int size)
    {
        if (!CanSend(size))
        {
            throw new InvalidOperationException(
                "Replication send budget exceeded.");
        }

        RemainingPackets--;

        RemainingBytes -= size;
    }
}