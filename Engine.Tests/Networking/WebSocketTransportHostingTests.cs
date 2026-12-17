using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Engine.Hosting.Server.WebSockets;
using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace Engine.Tests.Networking;

public sealed class WebSocketTransportHostingTests
{
    [Fact]
    public async Task Kestrel_WebSocket_RoundTripsReliablePackets()
    {
        var port = GetFreeTcpPort();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls(
            "http://127.0.0.1:" + port);

        await using var app = builder.Build();

        using var serverTransport = new WebSocketTransport();
        using var clientTransport = new WebSocketTransport(
            new WebSocketTransportOptions
            {
                ConnectTimeout = TimeSpan.FromSeconds(8),
                CloseTimeout = TimeSpan.FromSeconds(1)
            });

        using var serverSession = new NetworkSession(serverTransport);
        using var clientSession = new NetworkSession(clientTransport);

        app.UseWebSocketTransport(
            "/network",
            serverTransport);

        await app.StartAsync();

        try
        {
            serverSession.Start();
            clientSession.Start();

            NetworkConnection? acceptedConnection = null;
            NetworkPacket? receivedByServer = null;
            NetworkPacket? receivedByClient = null;

            serverSession.ConnectionAccepted +=
                connection => acceptedConnection = connection;

            serverSession.PacketReceived +=
                (_, packet) => receivedByServer = packet;

            clientSession.PacketReceived +=
                (_, packet) => receivedByClient = packet;

            var clientConnection = clientSession.Connect(
                new NetworkEndpoint(
                    new Uri("ws://127.0.0.1:" + port + "/network")));

            await WaitForAsync(
                () =>
                    clientConnection.State == NetworkConnectionState.Connected &&
                    acceptedConnection is not null,
                () =>
                {
                    clientSession.Update();
                    serverSession.Update();
                });

            Assert.NotNull(acceptedConnection);

            var sourcePayload = new byte[] { 10, 20, 30, 40 };

            var outboundPacket = new NetworkPacket(
                new PacketId(77),
                NetworkChannel.Reliable,
                sourcePayload);

            Assert.True(
                clientSession.Send(
                    clientConnection.Id,
                    outboundPacket));

            // Send must copy caller-owned memory before returning.
            Array.Fill(sourcePayload, (byte)0);

            Assert.False(
                clientSession.Send(
                    clientConnection.Id,
                    new NetworkPacket(
                        new PacketId(78),
                        NetworkChannel.Unreliable,
                        new byte[] { 1 })));

            await WaitForAsync(
                () => receivedByServer.HasValue,
                () =>
                {
                    clientSession.Update();
                    serverSession.Update();
                });

            Assert.Equal(
                outboundPacket.Id,
                receivedByServer!.Value.Id);

            Assert.Equal(
                new byte[] { 10, 20, 30, 40 },
                receivedByServer.Value.Payload.ToArray());

            var responsePacket = new NetworkPacket(
                new PacketId(79),
                NetworkChannel.Reliable,
                new byte[] { 90, 91, 92 });

            Assert.True(
                serverSession.Send(
                    acceptedConnection!.Id,
                    responsePacket));

            await WaitForAsync(
                () => receivedByClient.HasValue,
                () =>
                {
                    clientSession.Update();
                    serverSession.Update();
                });

            Assert.Equal(
                responsePacket.Id,
                receivedByClient!.Value.Id);

            Assert.Equal(
                responsePacket.Payload.ToArray(),
                receivedByClient.Value.Payload.ToArray());

            Assert.True(
                clientSession.Disconnect(clientConnection.Id));

            await WaitForAsync(
                () => !serverSession.Connections.Any(),
                () =>
                {
                    clientSession.Update();
                    serverSession.Update();
                });
        }
        finally
        {
            await app.StopAsync();
        }
    }

    private static int GetFreeTcpPort()
    {
        using var listener = new TcpListener(
            IPAddress.Loopback,
            0);

        listener.Start();

        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task WaitForAsync(
        Func<bool> predicate,
        Action update)
    {
        var stopwatch = Stopwatch.StartNew();

        while (stopwatch.Elapsed < TimeSpan.FromSeconds(8))
        {
            update();

            if (predicate())
            {
                return;
            }

            await Task.Delay(5);
        }

        throw new Xunit.Sdk.XunitException(
            "Timed out waiting for the WebSocket integration condition.");
    }
}
