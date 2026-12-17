using System.Net;

namespace Engine.Networking.Connections;

public readonly record struct NetworkPeerAddress
{
    public NetworkPeerAddress(IPAddress address, int port)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port));

        Address = address;
        Port = port;
    }

    public IPAddress Address { get; }
    public int Port { get; }
}