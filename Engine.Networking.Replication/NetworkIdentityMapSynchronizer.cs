using Engine.ECS;
using Engine.ECS.Entities;
using Engine.Networking.Authority;

namespace Engine.Networking.Replication;

/// <summary>
/// Keeps NetworkIdentity components and NetworkEntityMap
/// consistent on the owning application thread.
/// </summary>
public sealed class NetworkIdentityMapSynchronizer : IDisposable
{
    private readonly World _world;

    private readonly NetworkEntityMap _entityMap;

    private readonly INetworkAuthority _authority;

    private readonly List<(
        EntityId Entity,
        NetworkEntityId NetworkId)> _mappings = new();

    private readonly Dictionary<NetworkEntityId, EntityId>
        _seenIds = new();

    private readonly List<EntityId>
        _pendingEntities = new();

    private bool _disposed;

    public NetworkIdentityMapSynchronizer(
        World world,
        NetworkEntityMap entityMap,
        INetworkAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(entityMap);
        ArgumentNullException.ThrowIfNull(authority);

        _world = world;
        _entityMap = entityMap;
        _authority = authority;

        _world.EntityDestroyed += OnEntityDestroyed;
    }

    /// <summary>
    /// Reconciles ECS identities with their network mappings.
    /// Returns the number of registrations, removals
    /// and ID assignments.
    /// </summary>
    public int Reconcile()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _seenIds.Clear();
        _pendingEntities.Clear();

        try
        {
            var changes = RemoveStaleMappings();

            ValidateIdentities();

            changes += RegisterAssignedIdentities();

            if (_authority.HasAuthority)
            {
                changes += AssignPendingIdentities();
            }

            return changes;
        }
        finally
        {
            _mappings.Clear();
            _seenIds.Clear();
            _pendingEntities.Clear();
        }
    }

    private int RemoveStaleMappings()
    {
        var changes = 0;

        _entityMap.CopyMappingsTo(_mappings);

        foreach (var mapping in _mappings)
        {
            if (!_world.Has<NetworkIdentity>(
                    mapping.Entity))
            {
                if (_entityMap.Unregister(mapping.Entity))
                {
                    changes++;
                }

                continue;
            }

            var identity =
                _world.GetReadOnly<NetworkIdentity>(
                    mapping.Entity);

            if (!identity.HasAssignedId)
            {
                if (_entityMap.Unregister(mapping.Entity))
                {
                    changes++;
                }

                continue;
            }

            if (identity.Id != mapping.NetworkId)
            {
                throw new InvalidOperationException(
                    $"Network identity mismatch for " +
                    $"entity '{mapping.Entity}'. " +
                    $"Component ID is '{identity.Id.Value}', " +
                    $"but map ID is " +
                    $"'{mapping.NetworkId.Value}'.");
            }
        }

        return changes;
    }

    private void ValidateIdentities()
    {
        foreach (var item in
                 _world.QueryReadOnly<NetworkIdentity>())
        {
            var entity = item.Entity;

            var identity = item.Component;

            if (!identity.HasAssignedId)
            {
                if (_authority.HasAuthority)
                {
                    _pendingEntities.Add(entity);
                }

                continue;
            }

            if (!_seenIds.TryAdd(identity.Id, entity))
            {
                var otherEntity = _seenIds[identity.Id];

                throw new InvalidOperationException(
                    $"Network ID '{identity.Id.Value}' " +
                    $"is assigned to both entity " +
                    $"'{otherEntity}' and entity '{entity}'.");
            }

            if (_entityMap.TryGetEntity(
                    identity.Id,
                    out var mappedEntity) &&
                mappedEntity != entity)
            {
                throw new InvalidOperationException(
                    $"Network ID '{identity.Id.Value}' " +
                    $"is already mapped to entity " +
                    $"'{mappedEntity}'.");
            }
        }
    }

    private int RegisterAssignedIdentities()
    {
        var changes = 0;

        foreach (var pair in _seenIds)
        {
            var networkId = pair.Key;

            var entity = pair.Value;

            if (_entityMap.TryGetNetworkId(
                    entity,
                    out var existingId))
            {
                if (existingId != networkId)
                {
                    throw new InvalidOperationException(
                        $"Network identity mismatch " +
                        $"for entity '{entity}'.");
                }

                continue;
            }

            _entityMap.Register(entity, networkId);

            changes++;
        }

        return changes;
    }

    private int AssignPendingIdentities()
    {
        var changes = 0;

        foreach (var entity in _pendingEntities)
        {
            NetworkIdentity identity;

            do
            {
                identity = NetworkIdentity.Create();
            }
            while (_seenIds.ContainsKey(identity.Id) ||
                   _entityMap.TryGetEntity(
                       identity.Id,
                       out _));

            _seenIds.Add(identity.Id, entity);

            // Update the existing component without
            // changing ECS storage structure.
            _world.Get<NetworkIdentity>(entity) =
                identity;

            _entityMap.Register(entity, identity.Id);

            // One identity assignment and one registration.
            changes += 2;
        }

        return changes;
    }

    private void OnEntityDestroyed(EntityId entity)
    {
        _entityMap.Unregister(entity);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _world.EntityDestroyed -= OnEntityDestroyed;

        _mappings.Clear();
        _seenIds.Clear();
        _pendingEntities.Clear();

        _disposed = true;
    }
}