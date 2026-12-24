using Engine.Core.Commands;
using Engine.Core.Time;
using Engine.ECS;
using Engine.Networking.Connections;
using Engine.Networking.GameSessions.Commands;
using Engine.Networking.GameSessions.Integration;
using Engine.Networking.GameSessions.Participants;
using Engine.Networking.GameSessions.Sessions;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;
using Engine.Networking.Simulation;
using Engine.Networking.Transport;

namespace Engine.Tests.Networking.GameSessions;

public sealed class CommandIngressReconnectTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(
            1,
            new Guid("56c8a6d7-3929-4f44-babd-972854c613bc"),
            1);

    [Fact]
    public void Reconnect_InvalidatesOldCommandsAndResetsSequence()
    {
        using var world = new World();

        using var game = new GameSession(world);

        using var server =
            CreateSession(NetworkProtocolRole.Server);

        using var first =
            CreateSession(NetworkProtocolRole.Client);

        using var second =
            CreateSession(NetworkProtocolRole.Client);

        ParticipantId resume = default;

        using var membership = new PeerMembershipAdapter(
            server,
            game,
            _ => true,
            _ => resume,
            _ => true);

        var queue = new CommandQueue();

        using var dispatcher = new CommandDispatcher(queue);

        var handler = new TestHandler();

        using var registration =
            dispatcher.Register(handler);

        var entity = world.CreateEntity();

        bool Authorize(
            in CommandContext context,
            ICommand command)
        {
            return command is TestCommand &&
                   game.IsOwner(
                       context.ParticipantId,
                       entity);
        }

        using var ingress = new ServerCommandIngress(
            game,
            membership,
            queue,
            Authorize,
            new Tick(10));

        var address = Guid.NewGuid().ToString("N");

        server.Start(
            new NetworkListenEndpoint(address, 28601));

        first.Start(
            new NetworkListenEndpoint(
                address + "-first",
                28602));

        var firstConnection = first.Connect(
            new NetworkEndpoint(address, 28601));

        Pump(server, first);

        membership.ProcessPendingAdmissions();

        var oldPeer =
            Assert.Single(server.Protocol!.Peers);

        Assert.True(
            membership.TryGetParticipant(
                oldPeer.ConnectionId,
                out var participant));

        resume = participant!.Id;

        var oldBindingVersion =
            participant.BindingVersion;

        Assert.True(
            game.GrantOwnership(resume, entity));

        // Command for the current tick.
        Assert.Equal(
            CommandSubmissionResult.Accepted,
            ingress.SubmitRemote(
                oldPeer.ConnectionId,
                CreateEnvelope(10, 10, 100)));

        // Command for a future tick.
        Assert.Equal(
            CommandSubmissionResult.Accepted,
            ingress.SubmitRemote(
                oldPeer.ConnectionId,
                CreateEnvelope(11, 11, 200)));

        ingress.ProcessTick(new Tick(10));

        Assert.Equal(1, queue.Count);
        Assert.Equal(1, ingress.PendingCommandCount);

        // Disconnect before dispatching the current command.
        first.Disconnect(firstConnection.Id);

        Pump(server, first);

        membership.ProcessPendingAdmissions();

        Assert.Equal(
            ParticipantState.Disconnected,
            participant.State);

        Assert.Equal(0, ingress.PendingCommandCount);

        Assert.Equal(
            0,
            ingress.GetPendingCommandCount(resume));

        Assert.Equal(
            CommandSubmissionResult.ParticipantNotFound,
            ingress.SubmitRemote(
                oldPeer.ConnectionId,
                CreateEnvelope(12, 11, 300)));

        // Resume the same participant using a new connection.
        second.Start(
            new NetworkListenEndpoint(
                address + "-second",
                28603));

        second.Connect(
            new NetworkEndpoint(address, 28601));

        Pump(server, second);

        membership.ProcessPendingAdmissions();

        var newPeer = Assert.Single(
            server.Protocol.Peers.Where(
                peer => peer.ClientId.IsValid));

        Assert.True(
            membership.TryGetParticipant(
                newPeer.ConnectionId,
                out var resumed));

        Assert.Same(participant, resumed);

        Assert.Equal(
            ParticipantState.Active,
            resumed!.State);

        Assert.NotEqual(
            oldBindingVersion,
            resumed.BindingVersion);

        Assert.True(
            game.IsOwner(resume, entity));

        // Old command is still in CommandQueue,
        // but must not execute under the new binding.
        dispatcher.DispatchPending();

        Assert.Equal(0, handler.Value);
        Assert.Equal(0, queue.Count);

        // New binding accepts a fresh sequence.
        Assert.Equal(
            CommandSubmissionResult.Accepted,
            ingress.SubmitRemote(
                newPeer.ConnectionId,
                CreateEnvelope(1, 11, 5)));

        Assert.Equal(
            CommandSubmissionResult.DuplicateOrOutOfOrder,
            ingress.SubmitRemote(
                newPeer.ConnectionId,
                CreateEnvelope(1, 11, 500)));

        ingress.ProcessTick(new Tick(11));

        dispatcher.DispatchPending();

        Assert.Equal(5, handler.Value);
        Assert.Equal(0, ingress.PendingCommandCount);
        Assert.Equal(0, queue.Count);
    }

    private static NetworkCommandEnvelope CreateEnvelope(
        ulong sequence,
        ulong tick,
        int value)
    {
        return new NetworkCommandEnvelope(
            sequence,
            new Tick(tick),
            new ICommand[]
            {
                new TestCommand(value)
            });
    }

    private static NetworkSession CreateSession(
        NetworkProtocolRole role)
    {
        return new NetworkSession(
            new LoopbackTransport(),
            new NetworkProtocolOptions(role, Identity));
    }

    private static void Pump(
        NetworkSession server,
        NetworkSession client)
    {
        for (var i = 0; i < 10; i++)
        {
            client.Update();
            server.Update();
        }
    }

    private sealed record TestCommand(int Value) : ICommand;

    private sealed class TestHandler :
        ICommandHandler<TestCommand>
    {
        public int Value { get; private set; }

        public void Handle(TestCommand command)
        {
            Value += command.Value;
        }
    }
}