using Engine.Networking.Architecture;
using Engine.Networking.Authority;
using Engine.Networking.Connections;
using Engine.Networking.Sessions;
using Engine.Networking.Topology;
using Engine.Networking.Transport;

namespace Engine.Tests.Networking.Architecture;

public sealed class NetworkArchitectureTests
{
    [Fact]
    public void Authority_IsExposedThroughArchitecture()
    {
        using var transport =
            new LoopbackTransport();

        using var session =
            new NetworkSession(
                transport);

        var server =
            CreateNode(
                1,
                2101);

        var client =
            CreateNode(
                2,
                2102);

        var nodes =
            new[]
            {
            server,
            client
            };

        var authority =
            new FixedNetworkAuthority(
                client.Id,
                server.Id);

        var architecture =
            new NetworkArchitecture(
                session,
                new NetworkConfiguration(
                    client,
                    nodes,
                    new StarTopology(
                        server.Id),
                    authority));

        Assert.Same(
            authority,
            architecture.Authority);

        Assert.Equal(
            server.Id,
            architecture.AuthorityNode);

        Assert.False(
            architecture.HasAuthority);

        Assert.Equal(
            new NetworkListenEndpoint("node-2", 2102),
            architecture.Configuration.LocalListenEndpoint);
    }

    [Fact]
    public void Start_UsesConfiguredLocalListenEndpoint()
    {
        using var transport =
            new LoopbackTransport();

        using var session =
            new NetworkSession(
                transport);

        var server =
            CreateNode(
                1,
                2101);

        var nodes =
            new[]
            {
                server
            };

        var listenEndpoint =
            new NetworkListenEndpoint(
                "listen-node",
                3101);

        var architecture =
            new NetworkArchitecture(
                session,
                new NetworkConfiguration(
                    server,
                    listenEndpoint,
                    nodes,
                    new StarTopology(
                        server.Id),
                    new FixedNetworkAuthority(
                        server.Id,
                        server.Id)));

        architecture.Start();

        Assert.Equal(
            listenEndpoint,
            architecture.Configuration.LocalListenEndpoint);

        Assert.Equal(
            listenEndpoint,
            session.ListenEndpoint);

        architecture.Stop();
    }

    [Fact]
    public void Configuration_AllowsUriNodeWithoutLocalListenEndpoint()
    {
        var remoteNode =
            new NetworkNode(
                new NetworkNodeId(1),
                new NetworkEndpoint(
                    new Uri("wss://example.test/game")));

        var nodes =
            new[]
            {
                remoteNode
            };

        var authority =
            new FixedNetworkAuthority(
                remoteNode.Id,
                remoteNode.Id);

        var exception =
            Assert.Throws<ArgumentException>(
                () => new NetworkConfiguration(
                    remoteNode,
                    nodes,
                    new FullMeshP2PTopology(),
                    authority));

        Assert.Contains(
            "explicit local listen endpoint",
            exception.Message);

        var configuration =
            new NetworkConfiguration(
                remoteNode,
                null,
                nodes,
                new FullMeshP2PTopology(),
                authority);

        Assert.Null(
            configuration.LocalListenEndpoint);
    }

    [Fact]
    public void StarArchitecture_ClientsInitiateAndServerAccepts()
    {
        using var serverTransport =
            new LoopbackTransport();

        using var firstClientTransport =
            new LoopbackTransport();

        using var secondClientTransport =
            new LoopbackTransport();

        using var serverSession =
            new NetworkSession(
                serverTransport);

        using var firstClientSession =
            new NetworkSession(
                firstClientTransport);

        using var secondClientSession =
            new NetworkSession(
                secondClientTransport);

        var server =
            CreateNode(
                1,
                2001);

        var firstClient =
            CreateNode(
                2,
                2002);

        var secondClient =
            CreateNode(
                3,
                2003);

        var nodes =
            new[]
            {
                server,
                firstClient,
                secondClient
            };

        var serverArchitecture =
            new NetworkArchitecture(
                serverSession,
                new NetworkConfiguration(
                    server,
                    nodes,
                    new StarTopology(
                        server.Id),
                    new FixedNetworkAuthority(
                        server.Id,
                        server.Id)));

        var firstClientArchitecture =
            new NetworkArchitecture(
                firstClientSession,
                new NetworkConfiguration(
                    firstClient,
                    nodes,
                    new StarTopology(
                        server.Id),
                    new FixedNetworkAuthority(
                        firstClient.Id,
                        server.Id)));

        var secondClientArchitecture =
            new NetworkArchitecture(
                secondClientSession,
                new NetworkConfiguration(
                    secondClient,
                    nodes,
                    new StarTopology(
                        server.Id),
                    new FixedNetworkAuthority(
                        secondClient.Id,
                        server.Id)));

        serverArchitecture.Start();

        firstClientArchitecture.Start();

        secondClientArchitecture.Start();

        serverArchitecture.Update();

        Assert.Equal(
            2,
            serverArchitecture.Connections.Count);

        Assert.Single(
            firstClientArchitecture.Connections);

        Assert.Single(
            secondClientArchitecture.Connections);
    }

    private static NetworkNode CreateNode(
        ulong id,
        int port)
    {
        return new NetworkNode(
            new NetworkNodeId(id),
            new NetworkEndpoint(
                $"node-{id}",
                port));
    }
}