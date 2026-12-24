using Engine.Core.Commands;
using Engine.Core.Replays;
using Engine.Core.Time;
using Engine.ECS;
using Engine.Networking.Connections;
using Engine.Networking.GameSessions.Commands;
using Engine.Networking.GameSessions.Integration;
using Engine.Networking.GameSessions.Sessions;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;
using Engine.Networking.Simulation;
using Engine.Networking.Transport;

namespace Engine.Tests.Networking.GameSessions;

public sealed class NetworkCommandReceiverTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(
            1,
            new Guid("56c8a6d7-3929-4f44-babd-972854c613bc"),
            1);

    [Fact]
    public void Receive_AcceptsAdmittedParticipantCommand()
    {
        using var fixture = new Fixture();

        fixture.Admit();

        fixture.Send(1);

        Assert.Equal(
            1,
            fixture.Ingress.PendingCommandCount);

        fixture.Ingress.ProcessTick(new Tick(10));

        Assert.Equal(1, fixture.Queue.Count);
    }

    [Fact]
    public void Receive_RejectsCommandBeforeGameAdmission()
    {
        using var fixture = new Fixture();

        fixture.Send(1);

        Assert.Equal(
            0,
            fixture.Ingress.PendingCommandCount);

        fixture.Admit();

        fixture.Send(1);

        Assert.Equal(
            1,
            fixture.Ingress.PendingCommandCount);
    }

    [Fact]
    public void Receive_EnforcesPacketRateAndRefillsBudget()
    {
        using var fixture = new Fixture(
            new NetworkCommandRateLimits
            {
                MaxPacketsPerSecondPerConnection = 2
            });

        fixture.Admit();

        fixture.Send(1);
        fixture.Send(2);
        fixture.Send(3);

        Assert.Equal(
            2,
            fixture.Ingress.PendingCommandCount);

        fixture.Clock.Advance(
            TimeSpan.FromMilliseconds(500));

        fixture.Send(3);

        Assert.Equal(
            3,
            fixture.Ingress.PendingCommandCount);
    }

    [Fact]
    public void Receive_InvalidPayloadConsumesPacketBudget()
    {
        using var fixture = new Fixture(
            new NetworkCommandRateLimits
            {
                MaxPacketsPerSecondPerConnection = 1
            });

        fixture.Admit();

        fixture.SendRaw(new byte[] { 1, 2, 3 });

        fixture.Send(1);

        Assert.Equal(
            0,
            fixture.Ingress.PendingCommandCount);

        fixture.Clock.Advance(
            TimeSpan.FromSeconds(1));

        fixture.Send(1);

        Assert.Equal(
            1,
            fixture.Ingress.PendingCommandCount);
    }

    [Fact]
    public void Receive_EnforcesByteBudget()
    {
        using var fixture = new Fixture(
            new NetworkCommandRateLimits
            {
                MaxBytesPerSecondPerConnection = 512
            });

        fixture.Admit();

        fixture.SendRaw(new byte[512]);

        fixture.Send(1);

        Assert.Equal(
            0,
            fixture.Ingress.PendingCommandCount);

        fixture.Clock.Advance(
            TimeSpan.FromSeconds(1));

        fixture.Send(1);

        Assert.Equal(
            1,
            fixture.Ingress.PendingCommandCount);
    }

    [Fact]
    public void Receive_DisposeStopsReceivingCommands()
    {
        using var fixture = new Fixture();

        fixture.Admit();

        fixture.Receiver.Dispose();

        fixture.Send(1);

        Assert.Equal(
            0,
            fixture.Ingress.PendingCommandCount);
    }

    private sealed record TestCommand(int Value) : ICommand;

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency =>
            TimeSpan.TicksPerSecond;

        public override long GetTimestamp() =>
            _timestamp;

        public void Advance(TimeSpan elapsed)
        {
            _timestamp += elapsed.Ticks;
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly World _world = new();

        private readonly GameSession _game;

        private readonly NetworkSession _server;

        private readonly NetworkSession _client;

        private readonly PeerMembershipAdapter _membership;

        private readonly NetworkCommandSender _sender;

        private readonly ConnectionId _connection;

        public Fixture(
            NetworkCommandRateLimits? rateLimits = null)
        {
            _game = new GameSession(_world);

            _server = new NetworkSession(
                new LoopbackTransport(),
                new NetworkProtocolOptions(
                    NetworkProtocolRole.Server,
                    Identity));

            _client = new NetworkSession(
                new LoopbackTransport(),
                new NetworkProtocolOptions(
                    NetworkProtocolRole.Client,
                    Identity));

            _membership = new PeerMembershipAdapter(
                _server,
                _game,
                _ => true);

            Queue = new CommandQueue();

            Ingress = new ServerCommandIngress(
                _game,
                _membership,
                Queue,
                AllowCommand,
                new Tick(10));

            var registry = new ReplayCommandRegistry();

            registry.Register<TestCommand>("test");

            Receiver = new NetworkCommandReceiver(
                _server,
                _membership,
                Ingress,
                registry,
                rateLimits: rateLimits,
                timeProvider: Clock);

            _sender = new NetworkCommandSender(
                _client,
                registry);

            var address = Guid.NewGuid().ToString("N");

            _server.Start(
                new NetworkListenEndpoint(address, 28501));

            _client.Start(
                new NetworkListenEndpoint(
                    address + "-client",
                    28502));

            _connection = _client.Connect(
                new NetworkEndpoint(
                    address,
                    28501)).Id;

            Pump();
        }

        public ManualTimeProvider Clock { get; } = new();

        public CommandQueue Queue { get; }

        public ServerCommandIngress Ingress { get; }

        public NetworkCommandReceiver Receiver { get; }

        public void Admit()
        {
            _membership.ProcessPendingAdmissions();
        }

        public void Send(ulong sequence)
        {
            Assert.True(
                _sender.Send(
                    _connection,
                    new NetworkCommandEnvelope(
                        sequence,
                        new Tick(10),
                        new ICommand[]
                        {
                            new TestCommand(1)
                        })));

            Pump();
        }

        public void SendRaw(byte[] payload)
        {
            Assert.True(
                _client.Send(
                    _connection,
                    new NetworkPacket(
                        NetworkCommandSender.EnvelopePacketId,
                        NetworkChannel.Reliable,
                        payload)));

            Pump();
        }

        private static bool AllowCommand(
            in CommandContext context,
            ICommand command)
        {
            return command is TestCommand;
        }

        private void Pump()
        {
            for (var i = 0; i < 10; i++)
            {
                _client.Update();
                _server.Update();
            }
        }

        public void Dispose()
        {
            Receiver.Dispose();
            Ingress.Dispose();

            Queue.Clear();

            _client.Dispose();
            _server.Dispose();

            _membership.Dispose();
            _game.Dispose();
            _world.Dispose();
        }
    }
}