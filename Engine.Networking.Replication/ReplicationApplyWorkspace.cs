namespace Engine.Networking.Replication;

/// <summary>
/// Reusable temporary storage for a single
/// replication apply operation.
/// </summary>
internal sealed class ReplicationApplyWorkspace
{
    private bool _active;

    public HashSet<string> IncomingIds { get; } =
        new(StringComparer.Ordinal);

    public List<ReplicatedComponentRegistry.PreparedComponent>
        PreparedComponents
    { get; } = new();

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
        IncomingIds.Clear();

        PreparedComponents.Clear();

        _active = false;
    }
}