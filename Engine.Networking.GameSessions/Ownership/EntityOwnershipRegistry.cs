using Engine.ECS.Entities;
using Engine.Networking.GameSessions.Participants;

namespace Engine.Networking.GameSessions.Ownership;

/// <summary>
/// Maintains bidirectional entity ownership mappings.
/// Access is restricted to the owning application thread.
/// </summary>
internal sealed class EntityOwnershipRegistry
{
    private readonly Dictionary<EntityId, ParticipantId>
        _owners = new();

    private readonly Dictionary<ParticipantId, HashSet<EntityId>>
        _ownedEntities = new();

    public int Count =>
        _owners.Count;

    public bool TryGetOwner(
        EntityId entity,
        out ParticipantId participantId)
    {
        return _owners.TryGetValue(
            entity,
            out participantId);
    }

    public bool IsOwner(
        ParticipantId participantId,
        EntityId entity)
    {
        return _owners.TryGetValue(entity, out var owner) &&
               owner == participantId;
    }

    public bool Grant(
        ParticipantId participantId,
        EntityId entity)
    {
        if (_owners.ContainsKey(entity))
        {
            return false;
        }

        AddToParticipant(participantId, entity);
        _owners.Add(entity, participantId);

        return true;
    }

    public bool Revoke(EntityId entity)
    {
        if (!_owners.Remove(entity, out var owner))
        {
            return false;
        }

        RemoveFromParticipant(owner, entity);

        return true;
    }

    public bool Transfer(
        EntityId entity,
        ParticipantId newOwner)
    {
        if (!_owners.TryGetValue(entity, out var oldOwner) ||
            oldOwner == newOwner)
        {
            return false;
        }

        AddToParticipant(newOwner, entity);
        _owners[entity] = newOwner;
        RemoveFromParticipant(oldOwner, entity);

        return true;
    }

    public int RevokeAll(
        ParticipantId participantId)
    {
        if (!_ownedEntities.Remove(
                participantId,
                out var entities))
        {
            return 0;
        }

        foreach (var entity in entities)
        {
            _owners.Remove(entity);
        }

        return entities.Count;
    }

    public int GetOwnedEntityCount(
        ParticipantId participantId)
    {
        return _ownedEntities.TryGetValue(
            participantId,
            out var entities)
            ? entities.Count
            : 0;
    }

    public void CopyOwnedEntities(
        ParticipantId participantId,
        ICollection<EntityId> destination)
    {
        if (!_ownedEntities.TryGetValue(
                participantId,
                out var entities))
        {
            return;
        }

        foreach (var entity in entities)
        {
            destination.Add(entity);
        }
    }

    public void Clear()
    {
        _owners.Clear();
        _ownedEntities.Clear();
    }

    private void AddToParticipant(
        ParticipantId participantId,
        EntityId entity)
    {
        if (!_ownedEntities.TryGetValue(
                participantId,
                out var entities))
        {
            entities = new HashSet<EntityId>();

            _ownedEntities.Add(
                participantId,
                entities);
        }

        entities.Add(entity);
    }

    private void RemoveFromParticipant(
        ParticipantId participantId,
        EntityId entity)
    {
        var entities = _ownedEntities[participantId];

        entities.Remove(entity);

        if (entities.Count == 0)
        {
            _ownedEntities.Remove(participantId);
        }
    }
}