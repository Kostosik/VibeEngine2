using Engine.ECS;
using Engine.Networking.GameSessions.Sessions;

namespace Engine.Tests.Networking.GameSessions;

public sealed class OwnershipLifecycleTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Restore_InvalidatesOwnership(bool useSnapshot)
    {
        using var world = new World();
        using var session = new GameSession(world);
        var participant = session.AddLocalParticipant();
        var entity = world.CreateEntity();

        Assert.True(session.GrantOwnership(participant.Id, entity));

        if (useSnapshot)
        {
            using var snapshot = world.CreateSnapshot();
            world.RestoreSnapshot(snapshot);
        }
        else
        {
            var state = world.CaptureState();
            world.RestoreState(state);
        }

        Assert.True(world.Exists(entity));
        Assert.False(session.IsOwner(participant.Id, entity));
        Assert.False(session.TryGetOwner(entity, out _));
        Assert.Equal(0, session.OwnedEntityCount);
        Assert.True(participant.IsActive);
        Assert.True(session.GrantOwnership(participant.Id, entity));
    }

    [Fact]
    public void DestroyEntity_RevokesOnlyDestroyedEntityOwnership()
    {
        using var world = new World();
        using var session = new GameSession(world);
        var participant = session.AddLocalParticipant();
        var first = world.CreateEntity();
        var second = world.CreateEntity();

        Assert.True(session.GrantOwnership(participant.Id, first));
        Assert.True(session.GrantOwnership(participant.Id, second));
        Assert.True(world.DestroyEntity(first));
        Assert.False(session.TryGetOwner(first, out _));
        Assert.True(session.IsOwner(participant.Id, second));
        Assert.Equal(1, session.OwnedEntityCount);
    }

    [Fact]
    public void Dispose_DoesNotDisposeWorld()
    {
        using var world = new World();
        using var session = new GameSession(world);
        var participant = session.AddLocalParticipant();
        var entity = world.CreateEntity();
        Assert.True(session.GrantOwnership(participant.Id, entity));

        session.Dispose();

        Assert.True(world.Exists(entity));
        Assert.True(world.DestroyEntity(entity));
        Assert.Equal(0, session.OwnedEntityCount);
    }
}
