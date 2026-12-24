using Engine.ECS;
using Engine.Networking.GameSessions.Participants;
using Engine.Networking.GameSessions.Sessions;
using Engine.Networking.Protocol;

namespace Engine.Tests.Networking.GameSessions;

public sealed class GameSessionTests
{
    [Fact]
    public void AddParticipants_CreatesLocalAndRemoteParticipants()
    {
        using var world = new World();
        using var session = new GameSession(world);

        var clientId = new NetworkClientId(10);

        var local = session.AddLocalParticipant();
        var remote = session.AddRemoteParticipant(clientId);

        Assert.NotEqual(local.Id, remote.Id);

        Assert.True(local.IsActive);
        Assert.True(local.IsLocal);
        Assert.False(local.HasNetworkBinding);
        Assert.False(local.ClientId.IsValid);

        Assert.True(remote.IsActive);
        Assert.False(remote.IsLocal);
        Assert.True(remote.HasNetworkBinding);
        Assert.Equal(clientId, remote.ClientId);

        Assert.Equal(2, session.ParticipantCount);
        Assert.Equal(1, session.BoundClientCount);

        Assert.True(session.TryGetParticipant(
            local.Id, out var foundLocal));

        Assert.Same(local, foundLocal);

        Assert.True(session.TryGetParticipantByClient(
            clientId, out var foundRemote));

        Assert.Same(remote, foundRemote);
    }

    [Fact]
    public void AddRemoteParticipant_RejectsInvalidAndDuplicateClient()
    {
        using var world = new World();
        using var session = new GameSession(world);

        var clientId = new NetworkClientId(10);
        var participant = session.AddRemoteParticipant(clientId);

        Assert.Throws<ArgumentException>(() =>
            session.AddRemoteParticipant(NetworkClientId.Invalid));

        Assert.Throws<InvalidOperationException>(() =>
            session.AddRemoteParticipant(clientId));

        Assert.Equal(1, session.ParticipantCount);
        Assert.Equal(1, session.BoundClientCount);

        Assert.True(session.TryGetParticipantByClient(
            clientId, out var found));

        Assert.Same(participant, found);
    }

    [Fact]
    public void RemoveParticipant_ReleasesBindingWithoutReusingIdentity()
    {
        using var world = new World();
        using var session = new GameSession(world);

        var clientId = new NetworkClientId(10);
        var participant = session.AddRemoteParticipant(clientId);

        Assert.True(session.RemoveParticipant(participant.Id));
        Assert.False(session.RemoveParticipant(participant.Id));

        Assert.Equal(ParticipantState.Removed, participant.State);
        Assert.False(participant.IsActive);
        Assert.False(participant.ClientId.IsValid);
        Assert.False(participant.HasNetworkBinding);

        Assert.False(session.TryGetParticipant(
            participant.Id, out _));

        Assert.False(session.TryGetParticipantByClient(
            clientId, out _));

        Assert.Equal(0, session.ParticipantCount);
        Assert.Equal(0, session.BoundClientCount);

        var replacement = session.AddRemoteParticipant(clientId);

        Assert.NotEqual(participant.Id, replacement.Id);
    }

    [Fact]
    public void Dispose_RemovesParticipantsAndRejectsFurtherOperations()
    {
        using var world = new World();
        using var session = new GameSession(world);

        var local = session.AddLocalParticipant();
        var remote = session.AddRemoteParticipant(
            new NetworkClientId(10));

        session.Dispose();
        session.Dispose();

        Assert.True(session.IsDisposed);

        Assert.Equal(ParticipantState.Removed, local.State);
        Assert.Equal(ParticipantState.Removed, remote.State);

        Assert.False(remote.ClientId.IsValid);
        Assert.False(remote.HasNetworkBinding);

        Assert.Equal(0, session.ParticipantCount);
        Assert.Equal(0, session.BoundClientCount);

        Assert.Throws<ObjectDisposedException>(() =>
            session.AddLocalParticipant());

        Assert.Throws<ObjectDisposedException>(() =>
            session.TryGetParticipant(local.Id, out _));
    }
}