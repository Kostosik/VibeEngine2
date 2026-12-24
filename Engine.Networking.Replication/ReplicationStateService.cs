using Engine.ECS;
using Engine.ECS.Entities;
using Engine.Serialization.Binary;

namespace Engine.Networking.Replication;

public sealed class ReplicationStateService
{
    private readonly ReplicatedComponentRegistry _registry;

    public ReplicationStateService(
        ReplicatedComponentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _registry = registry;
    }

    public ReplicatedEntityState Capture(
        World world,
        NetworkEntityMap entityMap,
        EntityId entity,
        SerializationContext context)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(entityMap);

        if (!world.Exists(entity))
        {
            throw new InvalidOperationException(
                $"Entity '{entity}' does not exist.");
        }

        if (!entityMap.TryGetNetworkId(
                entity,
                out var networkId))
        {
            throw new InvalidOperationException(
                $"Entity '{entity}' is not mapped " +
                "to a network entity ID.");
        }

        var components =
            new List<ReplicatedComponentState>();

        foreach (var entry in _registry.Entries)
        {
            if (!entry.Has(world, entity))
            {
                continue;
            }

            var payload = entry.Capture(
                world,
                entity,
                context);

            components.Add(
                ReplicatedComponentState.FromOwnedPayload(
                    entry.Id,
                    payload));
        }

        components.Sort(
            static (left, right) =>
                string.CompareOrdinal(
                    left.Id,
                    right.Id));

        return ReplicatedEntityState.FromOwnedComponents(
            networkId,
            components.ToArray());
    }

    public void Apply(
        World world,
        NetworkEntityMap entityMap,
        ReplicatedEntityState state,
        SerializationContext context)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(entityMap);
        ArgumentNullException.ThrowIfNull(state);

        if (!entityMap.TryGetEntity(
                state.Id,
                out var entity))
        {
            throw new InvalidOperationException(
                $"Network entity ID '{state.Id.Value}' " +
                "is not mapped to a local entity.");
        }

        if (!world.Exists(entity))
        {
            throw new InvalidOperationException(
                $"Mapped local entity '{entity}' " +
                "does not exist.");
        }

        var incomingIds = new HashSet<string>(
            state.Components.Count,
            StringComparer.Ordinal);

        var prepared =
            new List<
                ReplicatedComponentRegistry.PreparedComponent>(
                    state.Components.Count);

        // Validate and deserialize before mutating World.
        foreach (var component in state.Components)
        {
            if (component is null)
            {
                throw new InvalidDataException(
                    "Replicated component cannot be null.");
            }

            if (!incomingIds.Add(component.Id))
            {
                throw new InvalidDataException(
                    $"Replicated component '{component.Id}' " +
                    "appears more than once.");
            }

            if (!_registry.TryGetById(
                    component.Id,
                    out var entry))
            {
                throw new InvalidOperationException(
                    $"Replicated component '{component.Id}' " +
                    "is not registered.");
            }

            prepared.Add(
                entry.Prepare(
                    component.Payload.Span,
                    context));
        }

        // Remove components absent from the full state.
        foreach (var entry in _registry.Entries)
        {
            if (!incomingIds.Contains(entry.Id))
            {
                entry.Remove(world, entity);
            }
        }

        foreach (var component in prepared)
        {
            component.Apply(world, entity);
        }
    }
}