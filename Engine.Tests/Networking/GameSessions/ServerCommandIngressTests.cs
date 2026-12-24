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

public sealed class ServerCommandIngressTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(
            1,
            new Guid("56c8a6d7-3929-4f44-babd-972854c613bc"),
            1);

    [Fact]
    public void SubmitLocal_RejectsDuplicateAndOutOfOrderSequence()
    {
        using var fixture = new Fixture();

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 1));

        Assert.Equal(
            CommandSubmissionResult.DuplicateOrOutOfOrder,
            fixture.Submit(1, 10, 100));

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(3, 10, 2));

        Assert.Equal(
            CommandSubmissionResult.DuplicateOrOutOfOrder,
            fixture.Submit(2, 10, 100));

        fixture.ProcessTick(10);

        Assert.Equal(3, fixture.Handler.Value);
        Assert.Equal(0, fixture.Ingress.PendingCommandCount);
    }

    [Fact]
    public void SubmitLocal_RejectsInvalidParticipant()
    {
        using var fixture = new Fixture();

        var envelope = CreateEnvelope(1, 10, 1);

        Assert.Equal(
            CommandSubmissionResult.ParticipantNotFound,
            fixture.Ingress.SubmitLocal(
                ParticipantId.Invalid,
                envelope));

        var remote = fixture.Game.AddRemoteParticipant(
            new NetworkClientId(100));

        Assert.Equal(
            CommandSubmissionResult.InvalidParticipantKind,
            fixture.Ingress.SubmitLocal(
                remote.Id,
                envelope));

        Assert.Equal(0, fixture.Ingress.PendingCommandCount);
    }

    [Fact]
    public void SubmitLocal_EnforcesTickWindow()
    {
        using var fixture = new Fixture(
            new ServerCommandIngressOptions
            {
                MaxFutureTicks = 2
            });

        Assert.Equal(
            CommandSubmissionResult.TickTooOld,
            fixture.Submit(1, 9, 100));

        Assert.Equal(
            CommandSubmissionResult.TickTooFarAhead,
            fixture.Submit(1, 13, 100));

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 12, 5));

        fixture.ProcessTick(10);
        fixture.ProcessTick(11);

        Assert.Equal(0, fixture.Handler.Value);

        fixture.ProcessTick(12);

        Assert.Equal(5, fixture.Handler.Value);
        Assert.Equal(new Tick(13), fixture.Ingress.NextTick);

        Assert.Equal(
            CommandSubmissionResult.TickTooOld,
            fixture.Submit(2, 12, 100));
    }

    [Fact]
    public void SubmitLocal_RejectsEntireBatchAndPreservesSequence()
    {
        using var fixture = new Fixture(CreateSmallOptions());

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 1));

        Assert.Equal(
            CommandSubmissionResult.ParticipantTickLimitExceeded,
            fixture.Submit(2, 10, 10, 20));

        Assert.Equal(1, fixture.Ingress.PendingCommandCount);

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(2, 10, 2));

        fixture.ProcessTick(10);

        Assert.Equal(3, fixture.Handler.Value);
        Assert.Equal(0, fixture.Ingress.PendingCommandCount);
    }

    [Fact]
    public void SubmitLocal_EnforcesParticipantPendingLimit()
    {
        using var fixture = new Fixture(CreateSmallOptions());

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 1, 2));

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(2, 11, 3, 4));

        Assert.Equal(
            CommandSubmissionResult.ParticipantQueueFull,
            fixture.Submit(3, 12, 5));

        Assert.Equal(
            4,
            fixture.Ingress.GetPendingCommandCount(
                fixture.Local.Id));

        fixture.ProcessTick(10);

        Assert.Equal(
            2,
            fixture.Ingress.GetPendingCommandCount(
                fixture.Local.Id));

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(3, 12, 5));

        fixture.ProcessTick(11);
        fixture.ProcessTick(12);

        Assert.Equal(15, fixture.Handler.Value);
        Assert.Equal(0, fixture.Ingress.PendingCommandCount);
    }

    [Fact]
    public void SubmitLocal_EnforcesSessionLimits()
    {
        using var fixture = new Fixture(CreateSmallOptions());

        var second = fixture.Game.AddLocalParticipant();
        var third = fixture.Game.AddLocalParticipant();

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 1, 2));

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Ingress.SubmitLocal(
                second.Id,
                CreateEnvelope(1, 10, 3, 4)));

        Assert.Equal(
            CommandSubmissionResult.SessionTickLimitExceeded,
            fixture.Ingress.SubmitLocal(
                third.Id,
                CreateEnvelope(1, 10, 100)));

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(2, 11, 5, 6));

        Assert.Equal(
            CommandSubmissionResult.SessionQueueFull,
            fixture.Ingress.SubmitLocal(
                third.Id,
                CreateEnvelope(1, 12, 100)));

        Assert.Equal(6, fixture.Ingress.PendingCommandCount);

        fixture.ProcessTick(10);

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Ingress.SubmitLocal(
                third.Id,
                CreateEnvelope(1, 12, 7)));

        fixture.ProcessTick(11);
        fixture.ProcessTick(12);

        Assert.Equal(28, fixture.Handler.Value);
        Assert.Equal(0, fixture.Ingress.PendingCommandCount);
    }

    [Fact]
    public void ProcessTick_ReusesRingSlotsWithoutOldCommands()
    {
        using var fixture = new Fixture(
            new ServerCommandIngressOptions
            {
                MaxFutureTicks = 1
            });

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 5));

        fixture.ProcessTick(10);

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(2, 12, 7));

        fixture.ProcessTick(11);

        Assert.Equal(5, fixture.Handler.Value);

        fixture.ProcessTick(12);
        fixture.ProcessTick(13);

        Assert.Equal(12, fixture.Handler.Value);
        Assert.Equal(0, fixture.Ingress.PendingCommandCount);
    }

    [Fact]
    public void WorldRestore_PreservesSequenceAndReleasesCapacity()
    {
        using var fixture = new Fixture(CreateSmallOptions());

        var snapshot = fixture.World.CreateSnapshot();

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 100, 100));

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(2, 11, 100, 100));

        Assert.Equal(4, fixture.Ingress.PendingCommandCount);

        fixture.World.RestoreSnapshot(snapshot);

        Assert.Equal(
            CommandSubmissionResult.DuplicateOrOutOfOrder,
            fixture.Submit(2, 10, 100));

        Assert.Equal(0, fixture.Ingress.PendingCommandCount);

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(3, 10, 5, 7));

        fixture.ProcessTick(10);
        fixture.ProcessTick(11);

        Assert.Equal(12, fixture.Handler.Value);
        Assert.Equal(0, fixture.Ingress.PendingCommandCount);
    }

    [Fact]
    public void WorldRestore_InvalidatesAlreadyScheduledCommands()
    {
        using var fixture = new Fixture();

        var snapshot = fixture.World.CreateSnapshot();

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 100));

        fixture.Ingress.ProcessTick(new Tick(10));

        Assert.Equal(1, fixture.Queue.Count);

        fixture.World.RestoreSnapshot(snapshot);

        fixture.Dispatcher.DispatchPending();

        Assert.Equal(0, fixture.Handler.Value);
        Assert.Equal(0, fixture.Queue.Count);

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(2, 11, 5));

        fixture.ProcessTick(11);

        Assert.Equal(5, fixture.Handler.Value);
    }

    [Fact]
    public void WorldRestore_InvalidatesPendingCommands()
    {
        using var fixture = new Fixture();

        var snapshot = fixture.World.CreateSnapshot();

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 100));

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(2, 11, 200));

        Assert.Equal(2, fixture.Ingress.PendingCommandCount);

        fixture.World.RestoreSnapshot(snapshot);

        fixture.ProcessTick(10);
        fixture.ProcessTick(11);

        Assert.Equal(0, fixture.Handler.Value);
        Assert.Equal(0, fixture.Ingress.PendingCommandCount);

        Assert.Equal(
            0,
            fixture.Ingress.GetPendingCommandCount(
                fixture.Local.Id));

        Assert.Equal(new Tick(12), fixture.Ingress.NextTick);
    }

    [Fact]
    public void Dispatch_RejectsCommandAfterIngressDisposal()
    {
        using var fixture = new Fixture();

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 100));

        fixture.Ingress.ProcessTick(new Tick(10));

        fixture.Ingress.Dispose();

        fixture.Dispatcher.DispatchPending();

        Assert.Equal(0, fixture.Handler.Value);
        Assert.Equal(0, fixture.Queue.Count);
    }

    [Fact]
    public void Dispatch_RejectsCommandForDestroyedEntity()
    {
        using var fixture = new Fixture();

        var entity = fixture.World.CreateEntity();

        Assert.True(
            fixture.Game.GrantOwnership(
                fixture.Local.Id,
                entity));

        fixture.Authorization = (context, _) =>
            fixture.Game.IsOwner(
                context.ParticipantId,
                entity);

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 100));

        fixture.Ingress.ProcessTick(new Tick(10));

        fixture.World.DestroyEntity(entity);

        fixture.Dispatcher.DispatchPending();

        Assert.Equal(0, fixture.Handler.Value);
    }

    [Fact]
    public void Dispatch_RejectsCommandAfterOwnershipTransfer()
    {
        using var fixture = new Fixture();

        var entity = fixture.World.CreateEntity();

        var second = fixture.Game.AddLocalParticipant();

        Assert.True(
            fixture.Game.GrantOwnership(
                fixture.Local.Id,
                entity));

        fixture.Authorization = (context, _) =>
            fixture.Game.IsOwner(
                context.ParticipantId,
                entity);

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 100));

        fixture.Ingress.ProcessTick(new Tick(10));

        Assert.True(
            fixture.Game.TransferOwnership(
                entity,
                second.Id));

        fixture.Dispatcher.DispatchPending();

        Assert.Equal(0, fixture.Handler.Value);
        Assert.Equal(0, fixture.Queue.Count);
    }

    [Fact]
    public void Dispatch_RejectsCommandForForeignEntity()
    {
        using var fixture = new Fixture();

        var entity = fixture.World.CreateEntity();

        var second = fixture.Game.AddLocalParticipant();

        Assert.True(
            fixture.Game.GrantOwnership(
                second.Id,
                entity));

        fixture.Authorization = (context, _) =>
            fixture.Game.IsOwner(
                context.ParticipantId,
                entity);

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 100));

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Ingress.SubmitLocal(
                second.Id,
                CreateEnvelope(1, 10, 5)));

        fixture.ProcessTick(10);

        Assert.Equal(5, fixture.Handler.Value);
    }

    [Fact]
    public void ProcessTick_ZeroFutureWindowAllowsOnlyNextTick()
    {
        using var fixture = new Fixture(
            new ServerCommandIngressOptions
            {
                MaxFutureTicks = 0
            });

        Assert.Equal(
            CommandSubmissionResult.TickTooFarAhead,
            fixture.Submit(1, 11, 100));

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 5));

        fixture.ProcessTick(10);

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(2, 11, 7));

        fixture.ProcessTick(11);

        Assert.Equal(12, fixture.Handler.Value);
    }

    [Fact]
    public void Dispatch_RejectsUnauthorizedCommandAndContinues()
    {
        using var fixture = new Fixture();

        fixture.Authorization = (_, command) =>
            ((TestCommand)command).Value != 100;

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 1, 100, 2));

        fixture.ProcessTick(10);

        Assert.Equal(3, fixture.Handler.Value);
        Assert.Equal(0, fixture.Ingress.PendingCommandCount);
        Assert.Equal(0, fixture.Queue.Count);
    }

    [Fact]
    public void Dispatch_AuthorizesAgainstCurrentGameState()
    {
        using var fixture = new Fixture();

        fixture.Authorization = (_, _) =>
            fixture.Handler.Value == 0;

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 1, 100));

        fixture.ProcessTick(10);

        Assert.Equal(1, fixture.Handler.Value);
    }

    [Fact]
    public void Dispatch_RejectsParticipantRemovedAfterScheduling()
    {
        using var fixture = new Fixture();

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 100));

        fixture.Ingress.ProcessTick(new Tick(10));

        Assert.Equal(1, fixture.Queue.Count);

        Assert.True(
            fixture.Game.RemoveParticipant(
                fixture.Local.Id));

        fixture.Dispatcher.DispatchPending();

        Assert.Equal(0, fixture.Handler.Value);
        Assert.Equal(0, fixture.Queue.Count);
    }

    [Fact]
    public void RemoveParticipant_ReleasesPendingCapacity()
    {
        using var fixture = new Fixture(CreateSmallOptions());

        var second = fixture.Game.AddLocalParticipant();

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(1, 10, 100, 100));

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Submit(2, 11, 100, 100));

        Assert.Equal(
            CommandSubmissionResult.Accepted,
            fixture.Ingress.SubmitLocal(
                second.Id,
                CreateEnvelope(1, 10, 5)));

        Assert.Equal(5, fixture.Ingress.PendingCommandCount);

        Assert.True(
            fixture.Game.RemoveParticipant(
                fixture.Local.Id));

        Assert.Equal(1, fixture.Ingress.PendingCommandCount);

        Assert.Equal(
            0,
            fixture.Ingress.GetPendingCommandCount(
                fixture.Local.Id));

        fixture.ProcessTick(10);
        fixture.ProcessTick(11);

        Assert.Equal(5, fixture.Handler.Value);
        Assert.Equal(0, fixture.Ingress.PendingCommandCount);
    }

    [Fact]
    public void SubmitRemote_RejectsUnknownConnection()
    {
        using var fixture = new Fixture();

        Assert.Equal(
            CommandSubmissionResult.ParticipantNotFound,
            fixture.Ingress.SubmitRemote(
                default,
                CreateEnvelope(1, 10, 100)));

        Assert.Equal(0, fixture.Ingress.PendingCommandCount);
    }

    private static ServerCommandIngressOptions CreateSmallOptions()
    {
        return new ServerCommandIngressOptions
        {
            MaxCommandsPerBatch = 2,
            MaxFutureTicks = 2,
            MaxPendingCommandsPerParticipant = 4,
            MaxPendingCommands = 6,
            MaxCommandsPerParticipantPerTick = 2,
            MaxCommandsPerTick = 4
        };
    }

    private static NetworkCommandEnvelope CreateEnvelope(
        ulong sequence,
        ulong tick,
        params int[] values)
    {
        var commands = new ICommand[values.Length];

        for (var i = 0; i < values.Length; i++)
        {
            commands[i] = new TestCommand(values[i]);
        }

        return new NetworkCommandEnvelope(
            sequence,
            new Tick(tick),
            commands);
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

    private sealed class Fixture : IDisposable
    {
        private readonly World _world = new();

        private readonly NetworkSession _network;

        private readonly PeerMembershipAdapter _membership;

        private readonly IDisposable _registration;
        public World World => _world;
        public Fixture(
            ServerCommandIngressOptions? options = null)
        {

            Game = new GameSession(_world);

            _network = new NetworkSession(
                new LoopbackTransport(),
                new NetworkProtocolOptions(
                    NetworkProtocolRole.Server,
                    Identity));

            _membership = new PeerMembershipAdapter(
                _network,
                Game,
                _ => true);

            Local = Game.AddLocalParticipant();

            Queue = new CommandQueue();

            Dispatcher = new CommandDispatcher(Queue);

            Handler = new TestHandler();

            _registration = Dispatcher.Register(Handler);

            Ingress = new ServerCommandIngress(
                Game,
                _membership,
                Queue,
                Authorize,
                new Tick(10),
                options);
        }

        public GameSession Game { get; }

        public GameSessionParticipant Local { get; }

        public CommandQueue Queue { get; }

        public CommandDispatcher Dispatcher { get; }

        public TestHandler Handler { get; }

        public ServerCommandIngress Ingress { get; }

        public Func<CommandContext, ICommand, bool>
            Authorization
        { get; set; } = (_, _) => true;

        public CommandSubmissionResult Submit(
            ulong sequence,
            ulong tick,
            params int[] values)
        {
            return Ingress.SubmitLocal(
                Local.Id,
                CreateEnvelope(sequence, tick, values));
        }

        public void ProcessTick(ulong tick)
        {
            Ingress.ProcessTick(new Tick(tick));

            Dispatcher.DispatchPending();
        }

        private bool Authorize(
            in CommandContext context,
            ICommand command)
        {
            return Authorization(context, command);
        }

        public void Dispose()
        {
            Ingress.Dispose();

            _registration.Dispose();
            Dispatcher.Dispose();

            Queue.Clear();

            _membership.Dispose();
            _network.Dispose();

            Game.Dispose();
            _world.Dispose();
        }
    }
}