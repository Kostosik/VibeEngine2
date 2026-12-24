namespace Engine.Networking.Replication;

public sealed class ReplicatedComponentState
{
    public ReplicatedComponentState(
        string id,
        ReadOnlyMemory<byte> payload)
        : this(id, payload.ToArray())
    {
    }

    private ReplicatedComponentState(
        string id,
        byte[] ownedPayload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(ownedPayload);

        Id = id;
        Payload = ownedPayload;
    }

    internal static ReplicatedComponentState FromOwnedPayload(
        string id,
        byte[] payload)
    {
        return new ReplicatedComponentState(id, payload);
    }

    public string Id { get; }

    public ReadOnlyMemory<byte> Payload { get; }
}