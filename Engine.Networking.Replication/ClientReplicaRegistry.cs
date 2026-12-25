using Engine.ECS;
using Engine.ECS.Entities;
using Engine.Serialization.Binary;

namespace Engine.Networking.Replication;

/// <summary>
/// Owns entities created by a client replication stream.
/// Used on the owning application thread.
/// </summary>
internal sealed class ClientReplicaRegistry
{
    private readonly World _world;

    private readonly NetworkEntityMap _entityMap;

    private readonly ReplicationEntityService _entityService;

    private readonly SerializationContext _context;
    private readonly ReplicationApplyWorkspace
    _applyWorkspace = new();
    private readonly Dictionary<NetworkEntityId, EntityId>
        _replicas = new();

    private ulong _observedStateRestoreVersion;

    public ClientReplicaRegistry(
        World world,
        NetworkEntityMap entityMap,
        ReplicationEntityService entityService,
        SerializationContext context)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(entityMap);
        ArgumentNullException.ThrowIfNull(entityService);

        _world = world;
        _entityMap = entityMap;
        _entityService = entityService;
        _context = context;

        _observedStateRestoreVersion =
            world.StateRestoreVersion;
    }

    public int Count => _replicas.Count;

    public bool IsWorldStateCurrent =>
        _observedStateRestoreVersion ==
        _world.StateRestoreVersion;

    public EntityId Spawn(
        ReplicatedEntityState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        EnsureWorldStateCurrent();

        if (_replicas.ContainsKey(state.Id))
        {
            throw new InvalidDataException(
                $"Replica '{state.Id.Value}' already exists.");
        }

        if (_entityMap.TryGetEntity(state.Id, out _))
        {
            throw new InvalidDataException(
                $"Network entity ID '{state.Id.Value}' " +
                "is already mapped outside this stream.");
        }

        var entity = _entityService.Spawn(
            _world,
            _entityMap,
            state,
            _context,
            _applyWorkspace);

        try
        {
            _replicas.Add(state.Id, entity);
        }
        catch
        {
            DestroyOwnedEntity(state.Id, entity);

            throw;
        }

        return entity;
    }

    public void Update(
        ReplicatedEntityState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        EnsureWorldStateCurrent();

        RequireReplica(state.Id);

        _entityService.Update(
            _world,
            _entityMap,
            state,
            _context,
            _applyWorkspace);
    }

    public void Despawn(
        NetworkEntityId networkId)
    {
        EnsureWorldStateCurrent();

        var entity = RequireReplica(networkId);

        DestroyOwnedEntity(networkId, entity);

        _replicas.Remove(networkId);
    }

    public void Clear()
    {
        if (!IsWorldStateCurrent)
        {
            ResetAfterWorldRestore();

            return;
        }

        foreach (var replica in _replicas)
        {
            if (!IsWorldStateCurrent)
            {
                break;
            }

            DestroyOwnedEntity(
                replica.Key,
                replica.Value);
        }

        if (!IsWorldStateCurrent)
        {
            ResetAfterWorldRestore();

            return;
        }

        _replicas.Clear();
    }
    private void ResetAfterWorldRestore()
    {
        _replicas.Clear();

        _observedStateRestoreVersion =
            _world.StateRestoreVersion;
    }
    private EntityId RequireReplica(
        NetworkEntityId networkId)
    {
        if (!_replicas.TryGetValue(
                networkId,
                out var entity))
        {
            throw new InvalidDataException(
                $"Replica '{networkId.Value}' " +
                "does not belong to this stream.");
        }

        if (!_world.Exists(entity))
        {
            throw new InvalidOperationException(
                $"Local replica '{entity}' no longer exists.");
        }

        if (!_entityMap.TryGetEntity(
                networkId,
                out var mappedEntity) ||
            mappedEntity != entity)
        {
            throw new InvalidOperationException(
                $"Mapping for replica '{networkId.Value}' " +
                "is inconsistent.");
        }

        if (!_world.Has<NetworkIdentity>(entity) ||
            _world.GetReadOnly<NetworkIdentity>(entity).Id
                != networkId)
        {
            throw new InvalidOperationException(
                $"Identity for replica '{networkId.Value}' " +
                "is inconsistent.");
        }

        return entity;
    }

    private void DestroyOwnedEntity(
        NetworkEntityId networkId,
        EntityId entity)
    {
        if (!IsWorldStateCurrent)
        {
            return;
        }

        if (_world.Exists(entity))
        {
            _world.DestroyEntity(entity);
        }

        if (!IsWorldStateCurrent)
        {
            return;
        }

        if (_entityMap.TryGetEntity(
                networkId,
                out var mappedEntity) &&
            mappedEntity == entity)
        {
            _entityMap.Unregister(entity);
        }
    }

    private void EnsureWorldStateCurrent()
    {
        if (!IsWorldStateCurrent)
        {
            throw new InvalidOperationException(
                "World state was restored during " +
                "the replication stream.");
        }
    }
}