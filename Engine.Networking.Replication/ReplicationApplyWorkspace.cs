namespace Engine.Networking.Replication;

/// <summary>
/// Reusable temporary storage for a single
/// replication apply operation.
/// </summary>
internal sealed class ReplicationApplyWorkspace
{
    private bool _active;

    private readonly Dictionary<
        ReplicatedComponentRegistry.Entry,
        ReplicatedComponentRegistry.PreparedComponent>
        _preparedCache =
            new(ReferenceEqualityComparer.Instance);

    public HashSet<string> IncomingIds { get; } =
        new(StringComparer.Ordinal);

    public List<ReplicatedComponentRegistry.PreparedComponent>
        PreparedComponents
    { get; } = new();

    public bool TryGetPrepared(
        ReplicatedComponentRegistry.Entry entry,
        out ReplicatedComponentRegistry.PreparedComponent prepared)
    {
        return _preparedCache.TryGetValue(
            entry,
            out prepared!);
    }

    public void RegisterPrepared(
        ReplicatedComponentRegistry.Entry entry,
        ReplicatedComponentRegistry.PreparedComponent prepared)
    {
        _preparedCache.Add(entry, prepared);
    }

    public void Begin(int componentCount)
    {
        if (_active)
        {
            throw new InvalidOperationException(
                "Replication apply workspace " +
                "cannot be used reentrantly.");
        }

        IncomingIds.EnsureCapacity(componentCount);

        PreparedComponents.EnsureCapacity(componentCount);

        _active = true;
    }

    public void End()
    {
        foreach (var component in PreparedComponents)
        {
            component.Clear();
        }

        IncomingIds.Clear();

        PreparedComponents.Clear();

        _active = false;
    }
}