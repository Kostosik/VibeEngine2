namespace Engine.Networking.Replication;

public sealed class ReplicatedEntityState
{
    public ReplicatedEntityState(
        NetworkEntityId id,
        IReadOnlyList<ReplicatedComponentState> components)
        : this(id, CopyComponents(components))
    {
    }

    private ReplicatedEntityState(
        NetworkEntityId id,
        ReplicatedComponentState[] ownedComponents)
    {
        if (!id.IsValid)
        {
            throw new ArgumentException(
                "Network entity ID must be valid.",
                nameof(id));
        }

        ArgumentNullException.ThrowIfNull(ownedComponents);

        Id = id;
        Components = Array.AsReadOnly(ownedComponents);
    }

    internal static ReplicatedEntityState FromOwnedComponents(
        NetworkEntityId id,
        ReplicatedComponentState[] components)
    {
        return new ReplicatedEntityState(id, components);
    }

    private static ReplicatedComponentState[] CopyComponents(
        IReadOnlyList<ReplicatedComponentState> components)
    {
        ArgumentNullException.ThrowIfNull(components);

        return components.ToArray();
    }

    public NetworkEntityId Id { get; }

    public IReadOnlyList<ReplicatedComponentState> Components { get; }
}