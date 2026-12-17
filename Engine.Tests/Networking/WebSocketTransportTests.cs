using Engine.Networking.Connections;
using Engine.Networking.Transport;

namespace Engine.Tests.Networking;

public sealed class WebSocketTransportTests
{
    [Fact]
    public void StartWithoutListener_AdvertisesReliableOnly()
    {
        using var transport = new WebSocketTransport();

        Assert.Equal(
            NetworkTransportCapabilities.Reliable,
            transport.Capabilities);

        transport.Start(null);

        Assert.True(transport.IsRunning);

        transport.Stop();

        Assert.False(transport.IsRunning);
    }

    [Fact]
    public void Start_WithListenEndpoint_IsRejected()
    {
        using var transport = new WebSocketTransport();

        Assert.Throws<NotSupportedException>(
            () => transport.Start(
                new NetworkListenEndpoint("127.0.0.1", 8080)));
    }

    [Fact]
    public void Connect_RequiresWsOrWssUri()
    {
        using var transport = new WebSocketTransport();

        transport.Start(null);

        Assert.Throws<ArgumentException>(
            () => transport.Connect(
                new NetworkEndpoint("127.0.0.1", 8080)));

        Assert.Throws<ArgumentException>(
            () => transport.Connect(
                new NetworkEndpoint(
                    new Uri("https://127.0.0.1/network"))));
    }
}
