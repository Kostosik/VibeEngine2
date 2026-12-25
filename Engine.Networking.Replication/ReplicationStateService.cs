using Engine.ECS;
using Engine.ECS.Entities;
using Engine.Serialization.Binary;
using System.Buffers;

namespace Engine.Networking.Replication;

public sealed class ReplicationStateService
{
    private readonly ReplicatedComponentRegistry _registry;
    internal ReplicatedComponentRegistry Registry =>
    _registry;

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
        return Capture(
            world,
            entityMap,
            entity,
            context,
            buffer: null,
            components: new List<ReplicatedComponentState>());
    }

    internal ReplicatedEntityState Capture(
        World world,
        NetworkEntityMap entityMap,
        EntityId entity,
        SerializationContext context,
        ArrayBufferWriter<byte>? buffer,
        List<ReplicatedComponentState> components)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(entityMap);
        ArgumentNullException.ThrowIfNull(components);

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

        components.Clear();

        try
        {
            var entries =
                _registry.GetOrderedEnumerator();

            while (entries.MoveNext())
            {
                var entry = entries.Current;

                if (!entry.Has(world, entity))
                {
                    continue;
                }

                var payload = entry.Capture(
                    world,
                    entity,
                    context,
                    buffer);

                components.Add(
                    ReplicatedComponentState.FromOwnedPayload(
                        entry.Id,
                        payload));
            }

            return ReplicatedEntityState.FromOwnedComponents(
                networkId,
                components.ToArray());
        }
        finally
        {
            components.Clear();
        }
    }

    public void Apply(
    World world,
    NetworkEntityMap entityMap,
    ReplicatedEntityState state,
    SerializationContext context)
    {
        Apply(
            world,
            entityMap,
            state,
            context,
            new ReplicationApplyWorkspace());
    }

    internal void Apply(
        World world,
        NetworkEntityMap entityMap,
        ReplicatedEntityState state,
        SerializationContext context,
        ReplicationApplyWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(entityMap);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(workspace);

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

        var components = state.Components;

        var count = components.Count;

        workspace.Begin(count);

        try
        {
            var incomingIds = workspace.IncomingIds;

            var prepared = workspace.PreparedComponents;

            // Validate and deserialize before mutating World.
            for (var i = 0; i < count; i++)
            {
                var component = components[i];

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
                entry.Prepare(
                    component.Payload.Span,
                    context,
                    workspace);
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
        finally
        {
            workspace.End();
        }
    }
}