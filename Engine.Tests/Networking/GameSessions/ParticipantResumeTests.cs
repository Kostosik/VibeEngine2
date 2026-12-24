using Engine.ECS;
using Engine.Networking.GameSessions.Participants;
using Engine.Networking.GameSessions.Sessions;
using Engine.Networking.Protocol;

namespace Engine.Tests.Networking.GameSessions;

public sealed class ParticipantResumeTests
{
    [Fact]
    public void DisconnectAndResume_PreserveIdentityAndOwnership()
    {
        using var world = new World();
        using var session = new GameSession(world);
        var oldClient = new NetworkClientId(1);
        var newClient = new NetworkClientId(2);
        var participant = session.AddRemoteParticipant(oldClient);
        var entity = world.CreateEntity();
        Assert.True(session.GrantOwnership(participant.Id, entity));

        Assert.True(session.DisconnectParticipant(oldClient));
        Assert.False(session.DisconnectParticipant(oldClient));
        Assert.Equal(ParticipantState.Disconnected, participant.State);
        Assert.False(participant.HasNetworkBinding);
        Assert.False(session.TryGetParticipantByClient(oldClient, out _));
        Assert.True(session.IsOwner(participant.Id, entity));

        Assert.True(session.TryResumeParticipant(participant.Id, newClient));
        Assert.True(session.TryGetParticipantByClient(newClient, out var resumed));
        Assert.Same(participant, resumed);
        Assert.True(participant.HasNetworkBinding);
        Assert.False(session.TryGetParticipantByClient(oldClient, out _));
        Assert.True(session.IsOwner(participant.Id, entity));
    }

    [Fact]
    public void Resume_RejectsInvalidTargetsAndOccupiedBindings()
    {
        using var world = new World();
        using var session = new GameSession(world);
        var first = session.AddRemoteParticipant(new NetworkClientId(1));
        var second = session.AddRemoteParticipant(new NetworkClientId(2));
        var local = session.AddLocalParticipant();
        var fresh = new NetworkClientId(3);

        Assert.False(session.TryResumeParticipant(first.Id, fresh));
        Assert.False(session.TryResumeParticipant(local.Id, fresh));
        Assert.True(session.DisconnectParticipant(first.ClientId));
        Assert.False(session.TryResumeParticipant(first.Id, second.ClientId));
        Assert.False(session.TryResumeParticipant(first.Id, NetworkClientId.Invalid));
        Assert.True(session.RemoveParticipant(first.Id));
        Assert.False(session.TryResumeParticipant(first.Id, fresh));
        Assert.Equal(1, session.BoundClientCount);
    }
}
