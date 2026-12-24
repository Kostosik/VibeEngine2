using Engine.ECS.Entities;
using Engine.Networking.GameSessions.Participants;
using Engine.Networking.GameSessions.Sessions;
using Engine.Networking.Protocol;

namespace Engine.Tests.Networking.GameSessions;

public sealed class EntityOwnershipTests
{
    [Fact]
    public void GrantOwnership_RejectsInvalidAndDuplicateOwnership()
    {
        using var session = new GameSession();

        var first = session.AddLocalParticipant();

        var second = session.AddRemoteParticipant(
            new NetworkClientId(10));

        var entity = new EntityId(1, 1);

        Assert.False(session.GrantOwnership(
            ParticipantId.Invalid, entity));

        Assert.False(session.GrantOwnership(
            new ParticipantId(999), entity));

        Assert.False(session.GrantOwnership(
            first.Id, EntityId.Invalid));

        Assert.True(session.GrantOwnership(
            first.Id, entity));

        Assert.False(session.GrantOwnership(
            first.Id, entity));

        Assert.False(session.GrantOwnership(
            second.Id, entity));

        Assert.True(session.IsOwner(first.Id, entity));
        Assert.False(session.IsOwner(second.Id, entity));

        Assert.True(session.TryGetOwner(
            entity, out var owner));

        Assert.Equal(first.Id, owner);
        Assert.Equal(1, session.OwnedEntityCount);
    }

    [Fact]
    public void TransferOwnership_UpdatesBothIndexes()
    {
        using var session = new GameSession();

        var first = session.AddLocalParticipant();
        var second = session.AddLocalParticipant();

        var entity = new EntityId(1, 1);

        Assert.True(session.GrantOwnership(
            first.Id, entity));

        Assert.False(session.TransferOwnership(
            entity, first.Id));

        Assert.False(session.TransferOwnership(
            entity, new ParticipantId(999)));

        Assert.True(session.TransferOwnership(
            entity, second.Id));

        Assert.False(session.IsOwner(first.Id, entity));
        Assert.True(session.IsOwner(second.Id, entity));

        Assert.Equal(0, session.GetOwnedEntityCount(first.Id));
        Assert.Equal(1, session.GetOwnedEntityCount(second.Id));
        Assert.Equal(1, session.OwnedEntityCount);

        var entities = new List<EntityId>();

        session.CopyOwnedEntities(second.Id, entities);

        Assert.Equal(entity, Assert.Single(entities));

        Assert.True(session.RevokeOwnership(entity));
        Assert.False(session.RevokeOwnership(entity));

        Assert.Equal(0, session.OwnedEntityCount);
        Assert.Equal(0, session.GetOwnedEntityCount(second.Id));
    }

    [Fact]
    public void RemoveParticipant_RevokesOnlyItsOwnership()
    {
        using var session = new GameSession();

        var first = session.AddLocalParticipant();
        var second = session.AddLocalParticipant();

        var entity1 = new EntityId(1, 1);
        var entity2 = new EntityId(2, 1);
        var entity3 = new EntityId(3, 1);

        Assert.True(session.GrantOwnership(
            first.Id, entity1));

        Assert.True(session.GrantOwnership(
            first.Id, entity2));

        Assert.True(session.GrantOwnership(
            second.Id, entity3));

        Assert.True(session.RemoveParticipant(first.Id));

        Assert.False(session.TryGetOwner(entity1, out _));
        Assert.False(session.TryGetOwner(entity2, out _));

        Assert.True(session.IsOwner(second.Id, entity3));

        Assert.Equal(0, session.GetOwnedEntityCount(first.Id));
        Assert.Equal(1, session.OwnedEntityCount);

        Assert.False(session.GrantOwnership(
            first.Id, entity1));
    }

    [Fact]
    public void Ownership_DistinguishesEntityGenerations()
    {
        using var session = new GameSession();

        var participant = session.AddLocalParticipant();

        var original = new EntityId(1, 1);
        var replacement = new EntityId(1, 2);

        Assert.True(session.GrantOwnership(
            participant.Id, original));

        Assert.True(session.IsOwner(
            participant.Id, original));

        Assert.False(session.IsOwner(
            participant.Id, replacement));
    }

    [Fact]
    public void Dispose_ClearsOwnership()
    {
        var session = new GameSession();

        var participant = session.AddLocalParticipant();
        var entity = new EntityId(1, 1);

        Assert.True(session.GrantOwnership(
            participant.Id, entity));

        session.Dispose();

        Assert.Equal(0, session.OwnedEntityCount);

        Assert.Throws<ObjectDisposedException>(() =>
            session.IsOwner(participant.Id, entity));
    }
}