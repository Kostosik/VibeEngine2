using Engine.ECS;
using Engine.Networking.Connections;
using Engine.Networking.GameSessions.Integration;
using Engine.Networking.GameSessions.Participants;
using Engine.Networking.GameSessions.Sessions;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;

namespace Engine.Tests.Networking.GameSessions;

public sealed class AdmissionRegressionTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(1, new Guid("56c8a6d7-3929-4f44-babd-972854c613bc"), 1);

    [Fact]
    public void AdmissionCompletionFailure_RevokesBindingAndProtocolAdmission()
    {
        using var world = new World();
        using var game = new GameSession(world);
        using var server = CreateSession(NetworkProtocolRole.Server);
        using var client = CreateSession(NetworkProtocolRole.Client);
        using var adapter = new PeerMembershipAdapter(server, game, peer =>
        {
            // Force duplicate binding at admission completion, not in the policy.
            game.AddRemoteParticipant(peer.ClientId);
            return true;
        });
        server.Start(new NetworkListenEndpoint("admission-failure", 28401));
        client.Start(new NetworkListenEndpoint("admission-failure-client", 28402));
        client.Connect(new NetworkEndpoint("admission-failure", 28401));
        Pump(server, client);

        var peer = Assert.Single(server.Protocol!.Peers);
        var id = peer.ClientId;
        Assert.True(id.IsValid);
        Assert.Throws<InvalidOperationException>(() => adapter.ProcessPendingAdmissions());
        Assert.False(game.TryGetParticipantByClient(id, out _));
        Assert.False(adapter.TryGetParticipant(peer.ConnectionId, out _));
        Assert.False(peer.ClientId.IsValid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reconnect_RequiresTrustedResumeApproval(bool authorize)
    {
        using var world = new World();
        using var game = new GameSession(world);
        using var server = CreateSession(NetworkProtocolRole.Server);
        using var first = CreateSession(NetworkProtocolRole.Client);
        using var second = CreateSession(NetworkProtocolRole.Client);
        ParticipantId resume = default;
        using var adapter = new PeerMembershipAdapter(server, game,
            _ => !resume.IsValid || authorize,
            _ => resume, _ => true);
        server.Start(new NetworkListenEndpoint("resume-regression", 28403));
        first.Start(new NetworkListenEndpoint("resume-first", 28404));
        var connection = first.Connect(new NetworkEndpoint("resume-regression", 28403));
        Pump(server, first);
        adapter.ProcessPendingAdmissions();
        var peer = Assert.Single(server.Protocol!.Peers);
        var oldClient = peer.ClientId;
        Assert.True(game.TryGetParticipantByClient(oldClient, out var participant));
        resume = participant!.Id;
        var entity = world.CreateEntity();
        Assert.True(game.GrantOwnership(resume, entity));

        first.Disconnect(connection.Id);
        Pump(server, first);
        adapter.ProcessPendingAdmissions();
        Assert.Equal(ParticipantState.Disconnected, participant.State);
        Assert.False(game.TryGetParticipantByClient(oldClient, out _));

        second.Start(new NetworkListenEndpoint("resume-second", 28405));
        second.Connect(new NetworkEndpoint("resume-regression", 28403));
        Pump(server, second);
        var newPeer = Assert.Single(server.Protocol.Peers.Where(p => p.ClientId.IsValid));
        var newClient = newPeer.ClientId;
        Assert.NotEqual(oldClient, newClient);
        adapter.ProcessPendingAdmissions();

        Assert.Equal(authorize, game.TryGetParticipantByClient(newClient, out var rebound));
        if (authorize) Assert.Same(participant, rebound);
        Assert.Equal(authorize ? ParticipantState.Active : ParticipantState.Disconnected, participant.State);
        Assert.True(game.IsOwner(resume, entity));
        Assert.False(game.TryGetParticipantByClient(oldClient, out _));
    }

    private static NetworkSession CreateSession(NetworkProtocolRole role) =>
        new(new LoopbackTransport(), new NetworkProtocolOptions(role, Identity));

    private static void Pump(NetworkSession server, NetworkSession client)
    {
        for (var i = 0; i < 10; i++)
        {
            client.Update();
            server.Update();
        }
    }
}
