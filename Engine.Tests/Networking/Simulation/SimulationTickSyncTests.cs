using Engine.Core.Time;
using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;
using Engine.Networking.Simulation;
using Engine.Networking.Transport;
using Engine.Tests.Application;

namespace Engine.Tests.Networking.Simulation;

public sealed class SimulationTickSyncTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(
            1,
            new Guid("12345678-1234-5678-9abc-123456789abc"),
            3);

    [Fact]
    public void Protocol_RoundTripAndRejectsInvalidPayload()
    {
        var sample = new SimulationTickSample(
            7,
            new Tick(100),
            30,
            12);

        var payload =
            SimulationTickProtocol.Serialize(sample);

        Assert.Equal(24, payload.Length);

        Assert.True(
            SimulationTickProtocol.TryDeserialize(
                payload,
                out var decoded));

        Assert.Equal(sample, decoded);

        Assert.False(
            SimulationTickProtocol.TryDeserialize(
                payload.AsSpan(0, 23),
                out _));

        Assert.False(
            SimulationTickProtocol.TryDeserialize(
                new byte[25],
                out _));

        Assert.False(
            SimulationTickProtocol.TryDeserialize(
                new byte[24],
                out _));

        Assert.Throws<ArgumentException>(
            () => SimulationTickProtocol.Serialize(
                sample with { Sequence = 0 }));

        Assert.Throws<ArgumentException>(
            () => SimulationTickProtocol.Serialize(
                sample with { NextTick = Tick.Zero }));

        Assert.Throws<ArgumentException>(
            () => SimulationTickProtocol.Serialize(
                sample with { SimulationRate = 0 }));

        Assert.Throws<ArgumentException>(
            () => SimulationTickProtocol.Serialize(
                sample with { MaxFutureTicks = -1 }));
    }

    [Fact]
    public void Server_PublishesLatestTickAtConfiguredInterval()
    {
        using var pair = new Pair();

        Assert.Equal(
            NetworkChannel.Unreliable,
            pair.ServerChannel.Channel);

        Assert.Null(pair.ClientChannel.LatestSample);

        pair.ServerChannel.Update(
            new Tick(100), 30, 12);

        pair.Client.Update();

        var first = Assert.IsType<ReceivedSimulationTickSample>(
            pair.ClientChannel.LatestSample);

        Assert.Equal(
            new SimulationTickSample(
                1, new Tick(100), 30, 12),
            first.Sample);

        pair.ServerClock.Advance(
            TimeSpan.FromMilliseconds(99));

        pair.ClientClock.Advance(
            TimeSpan.FromMilliseconds(99));

        pair.ServerChannel.Update(
            new Tick(103), 30, 12);

        pair.Client.Update();

        Assert.Equal(
            first,
            pair.ClientChannel.LatestSample);

        pair.ServerClock.Advance(
            TimeSpan.FromMilliseconds(1));

        pair.ClientClock.Advance(
            TimeSpan.FromMilliseconds(1));

        pair.ServerChannel.Update(
            new Tick(104), 30, 12);

        pair.Client.Update();

        var second = Assert.IsType<ReceivedSimulationTickSample>(
            pair.ClientChannel.LatestSample);

        Assert.Equal(
            new SimulationTickSample(
                2, new Tick(104), 30, 12),
            second.Sample);

        Assert.Equal(
            TimeSpan.FromMilliseconds(100),
            second.ReceivedAt - first.ReceivedAt);
    }

    [Fact]
    public void Client_IgnoresInvalidAndStaleSamples_AndClearsOnDisconnect()
    {
        using var pair = new Pair();

        pair.SendSample(
            new SimulationTickSample(
                10, new Tick(100), 30, 12));

        var latest = Assert.IsType<ReceivedSimulationTickSample>(
            pair.ClientChannel.LatestSample);

        pair.ClientClock.Advance(
            TimeSpan.FromMilliseconds(50));

        // Out-of-order sample.
        pair.SendSample(
            new SimulationTickSample(
                9, new Tick(99), 30, 12));

        Assert.Equal(
            latest,
            pair.ClientChannel.LatestSample);

        // Duplicate sequence.
        pair.SendSample(
            new SimulationTickSample(
                10, new Tick(101), 30, 12));

        Assert.Equal(
            latest,
            pair.ClientChannel.LatestSample);

        // Malformed payload.
        Assert.True(
            pair.Server.Send(
                pair.ServerPeer.ConnectionId,
                new NetworkPacket(
                    SimulationTickProtocol.SamplePacketId,
                    NetworkChannel.Unreliable,
                    new byte[23])));

        pair.Client.Update();

        Assert.Equal(
            latest,
            pair.ClientChannel.LatestSample);

        // New valid sample.
        pair.SendSample(
            new SimulationTickSample(
                11, new Tick(102), 30, 12));

        var updated = Assert.IsType<ReceivedSimulationTickSample>(
            pair.ClientChannel.LatestSample);

        Assert.Equal(11UL, updated.Sample.Sequence);

        Assert.Equal(
            new Tick(102),
            updated.Sample.NextTick);

        Assert.Equal(
            TimeSpan.FromMilliseconds(50),
            updated.ReceivedAt - latest.ReceivedAt);

        // Disconnect invalidates the authority and sample.
        Assert.True(
            pair.Client.Disconnect(
                pair.ClientPeer.ConnectionId));

        pair.ClientChannel.Update();

        Assert.False(
            pair.ClientChannel.AuthorityConnection.IsValid);

        Assert.Null(
            pair.ClientChannel.LatestSample);
    }

    private sealed class Pair : IDisposable
    {
        public TestClock ServerClock { get; } = new();

        public TestClock ClientClock { get; } = new();

        public NetworkSession Server { get; }

        public NetworkSession Client { get; }

        public NetworkPeer ServerPeer { get; }

        public NetworkPeer ClientPeer { get; }

        public ServerTickSyncChannel ServerChannel { get; }

        public ClientTickSyncChannel ClientChannel { get; }

        public Pair()
        {
            Server = new NetworkSession(
                new LoopbackTransport(),
                new NetworkProtocolOptions(
                    NetworkProtocolRole.Server,
                    Identity),
                ServerClock);

            Client = new NetworkSession(
                new LoopbackTransport(),
                new NetworkProtocolOptions(
                    NetworkProtocolRole.Client,
                    Identity),
                ClientClock);

            var endpoint =
                new NetworkListenEndpoint(
                    "tick-sync-server", 28321);

            Server.Start(endpoint);

            Client.Start(
                new NetworkListenEndpoint(
                    "tick-sync-client", 28322));

            Client.Connect(
                new NetworkEndpoint(
                    endpoint.Host,
                    endpoint.Port));

            for (var i = 0; i < 8; i++)
            {
                Client.Update();
                Server.Update();
            }

            ServerPeer =
                Assert.Single(Server.Protocol!.Peers);

            ClientPeer =
                Assert.Single(Client.Protocol!.Peers);

            Assert.Equal(
                NetworkPeerState.Admitted,
                ServerPeer.State);

            Assert.Equal(
                NetworkPeerState.Admitted,
                ClientPeer.State);

            ServerChannel = new ServerTickSyncChannel(
                Server,
                new ServerTickSyncOptions
                {
                    PublishInterval =
                        TimeSpan.FromMilliseconds(100)
                },
                ServerClock);

            ClientChannel = new ClientTickSyncChannel(
                Client,
                ClientClock);

            Assert.True(
                ClientChannel.TryBindAuthority(
                    ClientPeer.ConnectionId));
        }

        public void SendSample(
            SimulationTickSample sample)
        {
            Assert.True(
                Server.Send(
                    ServerPeer.ConnectionId,
                    new NetworkPacket(
                        SimulationTickProtocol.SamplePacketId,
                        NetworkChannel.Unreliable,
                        SimulationTickProtocol.Serialize(sample))));

            Client.Update();
        }

        public void Dispose()
        {
            ClientChannel.Dispose();
            Client.Dispose();
            Server.Dispose();
        }
    }
}