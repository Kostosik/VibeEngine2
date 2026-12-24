using Engine.ECS;
using Engine.ECS.Entities;

namespace Engine.Networking.Replication;

public sealed class NetworkEntityMap
{
    private readonly World _world;

    private readonly Dictionary<EntityId, NetworkEntityId>
        _networkIds = new();

    private readonly Dictionary<NetworkEntityId, EntityId>
        _entities = new();

    private ulong _observedStateRestoreVersion;

    public NetworkEntityMap(World world)
    {
        ArgumentNullException.ThrowIfNull(world);

        _world = world;

        _observedStateRestoreVersion =
            world.StateRestoreVersion;
    }

    public int Count
    {
        get
        {
            SynchronizeWorldState();

            return _networkIds.Count;
        }
    }

    public IReadOnlyList<(
        EntityId Entity,
        NetworkEntityId NetworkId)> GetMappings()
    {
        var mappings =
            new List<(EntityId, NetworkEntityId)>(Count);

        CopyMappingsTo(mappings, sorted: true);

        return mappings.ToArray();
    }

    /// <summary>
    /// Replaces the destination contents with current mappings.
    /// The destination capacity is retained between calls.
    /// </summary>
    public void CopyMappingsTo(
        List<(
            EntityId Entity,
            NetworkEntityId NetworkId)> destination,
        bool sorted = false)
    {
        ArgumentNullException.ThrowIfNull(destination);

        SynchronizeWorldState();

        destination.Clear();

        destination.EnsureCapacity(_networkIds.Count);

        foreach (var pair in _networkIds)
        {
            destination.Add(
                (pair.Key, pair.Value));
        }

        if (sorted)
        {
            destination.Sort(
                static (left, right) =>
                    left.NetworkId.Value.CompareTo(
                        right.NetworkId.Value));
        }
    }

    public void Register(
        EntityId entity,
        NetworkEntityId networkId)
    {
        SynchronizeWorldState();

        if (!_world.Exists(entity))
        {
            throw new InvalidOperationException(
                $"Entity '{entity}' does not exist.");
        }

        if (!networkId.IsValid)
        {
            throw new ArgumentException(
                "Network entity ID must be valid.",
                nameof(networkId));
        }

        if (_networkIds.TryGetValue(
                entity,
                out var existingId))
        {
            if (existingId == networkId)
            {
                return;
            }

            throw new InvalidOperationException(
                $"Entity '{entity}' is already mapped " +
                $"to network ID '{existingId.Value}'.");
        }

        if (_entities.TryGetValue(
                networkId,
                out var existingEntity))
        {
            throw new InvalidOperationException(
                $"Network entity ID '{networkId.Value}' " +
                $"is already mapped to entity " +
                $"'{existingEntity}'.");
        }

        _networkIds.Add(entity, networkId);

        _entities.Add(networkId, entity);
    }

    public bool Unregister(EntityId entity)
    {
        SynchronizeWorldState();

        if (!_networkIds.Remove(
                entity,
                out var networkId))
        {
            return false;
        }

        _entities.Remove(networkId);

        return true;
    }

    public bool TryGetNetworkId(
        EntityId entity,
        out NetworkEntityId networkId)
    {
        SynchronizeWorldState();

        return _networkIds.TryGetValue(
            entity,
            out networkId);
    }

    public bool TryGetEntity(
        NetworkEntityId networkId,
        out EntityId entity)
    {
        SynchronizeWorldState();

        return _entities.TryGetValue(
            networkId,
            out entity);
    }

    public void Clear()
    {
        _networkIds.Clear();

        _entities.Clear();

        _observedStateRestoreVersion =
            _world.StateRestoreVersion;
    }

    private void SynchronizeWorldState()
    {
        if (_observedStateRestoreVersion ==
            _world.StateRestoreVersion)
        {
            return;
        }

        Clear();
    }
}