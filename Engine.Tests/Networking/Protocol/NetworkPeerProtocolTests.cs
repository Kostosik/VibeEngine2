using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;

namespace Engine.Tests.Networking.Protocol;

public sealed class NetworkPeerProtocolTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(1, new Guid("12345678-1234-5678-9abc-123456789abc"), 3);

    [Fact]
    public void Server_AdmitsMatchingSimulationVersion()
    {
        var identity = Identity with
        {
            ProtocolVersion =
                NetworkProtocolIdentity.CurrentProtocolVersion,
            SimulationVersion = 2
        };

        var (protocol, sent, _) = Create(new(
            NetworkProtocolRole.Server, identity));

        var connection = Connect(
            protocol,
            1,
            NetworkConnectionDirection.Inbound);

        Receive(
            protocol,
            connection,
            new ProtocolMessage.ClientHello(identity, default));

        var accepted =
            Assert.IsType<ProtocolMessage.AdmissionAccepted>(
                Assert.Single(sent));

        Assert.Equal(identity, accepted.Identity);

        Receive(
            protocol,
            connection,
            new ProtocolMessage.AdmissionAck(
                accepted.ClientId));

        Assert.True(
            protocol.TryGetClientId(connection.Id, out _));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(3u)]
    public void Server_RejectsIncompatibleSimulationVersion(
    uint remoteVersion)
    {
        var identity = Identity with
        {
            ProtocolVersion =
                NetworkProtocolIdentity.CurrentProtocolVersion,
            SimulationVersion = 2
        };

        var evaluations = 0;

        var (protocol, sent, _) = Create(new(
            NetworkProtocolRole.Server, identity)
        {
            AdmissionPolicy = _ =>
            {
                evaluations++;
                return NetworkAdmissionResult.Accept();
            }
        });

        var connection = Connect(
            protocol,
            1,
            NetworkConnectionDirection.Inbound);

        Receive(
            protocol,
            connection,
            new ProtocolMessage.ClientHello(
                identity with
                {
                    SimulationVersion = remoteVersion
                },
                default));

        var rejected =
            Assert.IsType<ProtocolMessage.AdmissionRejected>(
                Assert.Single(sent));

        Assert.Equal(
            NetworkAdmissionReason.SimulationVersionMismatch,
            rejected.Reason);

        Assert.Equal(0, evaluations);

        Assert.False(
            protocol.TryGetClientId(connection.Id, out _));
    }

    [Fact]
    public void Server_AdmitsOnlyAfterMatchingAck_AndDoesNotReuseClientId()
    {
        var evaluations = 0;
        var (protocol, sent, disconnected) = Create(new(
            NetworkProtocolRole.Server, Identity)
        {
            AdmissionPolicy = request =>
            {
                evaluations++;
                Assert.Equal(new byte[] { 42 }, request.AdmissionData.ToArray());
                return NetworkAdmissionResult.Accept();
            }
        });

        var admitted = new List<NetworkClientId>();
        var left = new List<NetworkClientId>();
        var closed = 0;
        protocol.PeerAdmitted += peer => admitted.Add(peer.ClientId);
        protocol.PeerLeft += (peer, id) =>
        {
            Assert.False(peer.ClientId.IsValid);
            Assert.False(protocol.TryGetConnectionId(id, out _));
            left.Add(id);
        };
        protocol.PeerClosed += (_, _) => closed++;

        var hello = new ProtocolMessage.ClientHello(Identity, new byte[] { 42 });
        var connection = Connect(protocol, 1, NetworkConnectionDirection.Inbound);
        Receive(protocol, connection, hello);

        var accepted = Assert.IsType<ProtocolMessage.AdmissionAccepted>(Assert.Single(sent));
        Assert.True(accepted.ClientId.IsValid);
        Assert.True(protocol.TryGetPeer(connection.Id, out var peer));
        Assert.Equal(NetworkPeerState.AwaitingConfirmation, peer!.State);
        Assert.False(protocol.TryGetClientId(connection.Id, out _));
        Assert.False(protocol.TryGetConnectionId(accepted.ClientId, out _));
        Assert.Empty(admitted);

        Receive(protocol, connection, hello);
        Assert.Single(sent);
        Assert.Equal(1, evaluations);

        Receive(protocol, connection, new ProtocolMessage.AdmissionAck(accepted.ClientId));
        Receive(protocol, connection, new ProtocolMessage.AdmissionAck(accepted.ClientId));
        Receive(protocol, connection, hello);

        Assert.Equal(accepted.ClientId, Assert.Single(admitted));
        Assert.Equal(1, evaluations);
        Assert.True(protocol.TryGetClientId(connection.Id, out var clientId));
        Assert.Equal(accepted.ClientId, clientId);
        Assert.True(protocol.TryGetConnectionId(clientId, out var connectionId));
        Assert.Equal(connection.Id, connectionId);
        Assert.Null(peer.PendingHello);

        protocol.OnTransportDisconnected(connection);
        protocol.OnTransportDisconnected(connection);

        Assert.Equal(accepted.ClientId, Assert.Single(left));
        Assert.Equal(1, closed);
        Assert.Equal(NetworkPeerState.Closed, peer.State);
        Assert.False(protocol.TryGetClientId(connection.Id, out _));
        Assert.Empty(protocol.Peers);
        Assert.Empty(disconnected);

        var reconnect = Connect(protocol, 2, NetworkConnectionDirection.Inbound);
        Receive(protocol, reconnect, hello);
        var replacement = Assert.IsType<ProtocolMessage.AdmissionAccepted>(sent[^1]);
        Assert.True(replacement.ClientId.Value > accepted.ClientId.Value);
    }

    [Theory]
    [InlineData(2, 3, false, NetworkAdmissionReason.ProtocolVersionMismatch)]
    [InlineData(1, 3, true, NetworkAdmissionReason.ApplicationMismatch)]
    [InlineData(1, 4, false, NetworkAdmissionReason.ApplicationVersionMismatch)]
    public void Server_IncompatibleHello_RejectsBeforePolicyAndWaitsForCloseAck(
        uint protocolVersion,
        uint applicationVersion,
        bool otherApplication,
        NetworkAdmissionReason reason)
    {
        var evaluations = 0;
        var (protocol, sent, disconnected) = Create(new(
            NetworkProtocolRole.Server, Identity)
        {
            AdmissionPolicy = _ =>
            {
                evaluations++;
                return NetworkAdmissionResult.Accept();
            }
        });

        var connection = Connect(protocol, 1, NetworkConnectionDirection.Inbound);
        var identity = new NetworkProtocolIdentity(
            protocolVersion,
            otherApplication ? Guid.NewGuid() : Identity.ApplicationId,
            applicationVersion);

        Receive(protocol, connection, new ProtocolMessage.ClientHello(identity, default));

        var rejected = Assert.IsType<ProtocolMessage.AdmissionRejected>(Assert.Single(sent));
        Assert.Equal(reason, rejected.Reason);
        Assert.Equal(0, evaluations);
        Assert.Empty(disconnected);
        Assert.False(protocol.TryGetClientId(connection.Id, out _));
        Assert.True(protocol.TryGetPeer(connection.Id, out var peer));
        Assert.Equal(NetworkPeerState.Closing, peer!.State);
        Assert.False(peer.ReservedClientId.IsValid);

        Receive(protocol, connection, new ProtocolMessage.CloseAck());

        Assert.Equal(connection.Id, Assert.Single(disconnected));
        Assert.Empty(protocol.Peers);
        Assert.Equal(NetworkPeerState.Closed, peer.State);
    }

    [Theory]
    [InlineData(false, NetworkAdmissionReason.AdmissionDenied)]
    [InlineData(true, NetworkAdmissionReason.InternalError)]
    public void Server_PolicyDenialOrExceptionDoesNotAllocateId(
        bool throws,
        NetworkAdmissionReason reason)
    {
        var (protocol, sent, _) = Create(new(
            NetworkProtocolRole.Server, Identity)
        {
            AdmissionPolicy = _ => throws
                ? throw new InvalidOperationException("private server detail")
                : default
        });

        var connection = Connect(protocol, 1, NetworkConnectionDirection.Inbound);
        Receive(protocol, connection, new ProtocolMessage.ClientHello(Identity, default));

        Assert.Equal(reason,
            Assert.IsType<ProtocolMessage.AdmissionRejected>(Assert.Single(sent)).Reason);
        Assert.True(protocol.TryGetPeer(connection.Id, out var peer));
        Assert.False(peer!.ReservedClientId.IsValid);
        Assert.False(protocol.TryGetClientId(connection.Id, out _));
    }

    [Fact]
    public void Server_CapacityIncludesUnconfirmedReservations_AndReleasesThem()
    {
        var (protocol, sent, _) = Create(new(NetworkProtocolRole.Server, Identity)
        {
            MaxAdmittedPeers = 1
        });

        var hello = new ProtocolMessage.ClientHello(Identity, default);
        var first = Connect(protocol, 1, NetworkConnectionDirection.Inbound);
        var second = Connect(protocol, 2, NetworkConnectionDirection.Inbound);
        Receive(protocol, first, hello);
        Receive(protocol, second, hello);

        var accepted = Assert.IsType<ProtocolMessage.AdmissionAccepted>(sent[0]);

        Assert.Equal(NetworkAdmissionReason.ServerFull,
            Assert.IsType<ProtocolMessage.AdmissionRejected>(sent[1]).Reason);

        protocol.OnTransportDisconnected(first);
        var third = Connect(protocol, 3, NetworkConnectionDirection.Inbound);
        Receive(protocol, third, hello);
        Assert.True(Assert.IsType<ProtocolMessage.AdmissionAccepted>(sent[^1])
            .ClientId.Value > accepted.ClientId.Value);
    }

    [Fact]
    public void Server_PendingCapacityAndWrongDirectionDoNotAllocatePeer()
    {
        var (protocol, _, disconnected) = Create(new(
            NetworkProtocolRole.Server, Identity)
        {
            MaxPendingPeers = 1
        });

        var admittedCandidate = Connect(protocol, 1, NetworkConnectionDirection.Inbound);
        var extra = Connect(protocol, 2, NetworkConnectionDirection.Inbound);
        var wrongDirection = Connect(protocol, 3, NetworkConnectionDirection.Outbound);

        Assert.Equal(admittedCandidate.Id, Assert.Single(protocol.Peers).ConnectionId);
        Assert.Equal(new[] { extra.Id, wrongDirection.Id }, disconnected);
    }

    [Fact]
    public void Server_MismatchedAckRejectsAndReleasesReservation()
    {
        var (protocol, sent, _) = Create(new(NetworkProtocolRole.Server, Identity));
        var connection = Connect(protocol, 1, NetworkConnectionDirection.Inbound);
        Receive(protocol, connection, new ProtocolMessage.ClientHello(Identity, default));

        var accepted = Assert.IsType<ProtocolMessage.AdmissionAccepted>(sent[0]);
        Receive(protocol, connection,
            new ProtocolMessage.AdmissionAck(new NetworkClientId(accepted.ClientId.Value + 1)));

        Assert.Equal(NetworkAdmissionReason.ProtocolViolation,
            Assert.IsType<ProtocolMessage.AdmissionRejected>(sent[^1]).Reason);
        Assert.True(protocol.TryGetPeer(connection.Id, out var peer));
        Assert.False(peer!.ReservedClientId.IsValid);
        Assert.False(protocol.TryGetClientId(connection.Id, out _));
    }

    [Fact]
    public void Server_MalformedControlIsConsumedAndRejected()
    {
        var (protocol, sent, _) = Create(new(NetworkProtocolRole.Server, Identity));
        var connection = Connect(protocol, 1, NetworkConnectionDirection.Inbound);

        Assert.False(protocol.HandleControlPacket(connection.Id,
            new NetworkPacket(new PacketId(10), NetworkChannel.Reliable, default)));
        Assert.True(protocol.HandleControlPacket(connection.Id,
            new NetworkPacket(ProtocolMessageSerializer.ControlPacketId,
                NetworkChannel.Reliable, new byte[] { 255 })));

        Assert.Equal(NetworkAdmissionReason.InvalidHandshake,
            Assert.IsType<ProtocolMessage.AdmissionRejected>(Assert.Single(sent)).Reason);
    }

    [Fact]
    public void Client_AcknowledgesServerIdBeforePublishingAdmission()
    {
        var data = new byte[] { 42 };
        var (protocol, sent, _) = Create(new(NetworkProtocolRole.Client, Identity)
        {
            AdmissionData = data
        });
        data[0] = 99;

        var admissions = 0;
        protocol.PeerAdmitted += peer =>
        {
            Assert.IsType<ProtocolMessage.AdmissionAck>(sent[^1]);
            Assert.True(peer.ClientId.IsValid);
            admissions++;
        };

        var connection = Connect(protocol, 1, NetworkConnectionDirection.Outbound);
        var hello = Assert.IsType<ProtocolMessage.ClientHello>(Assert.Single(sent));
        Assert.Equal(new byte[] { 42 }, hello.AdmissionData.ToArray());

        var accepted = new ProtocolMessage.AdmissionAccepted(Identity, new NetworkClientId(8));
        Receive(protocol, connection, accepted);
        Receive(protocol, connection, accepted);

        Assert.Equal(1, admissions);
        Assert.Equal(2, sent.Count);
        Assert.True(protocol.TryGetClientId(connection.Id, out var clientId));
        Assert.Equal(accepted.ClientId, clientId);
    }

    [Fact]
    public void Client_FailedAckSendNeverPublishesAdmission()
    {
        var sends = 0;
        var disconnected = new List<ConnectionId>();
        var protocol = new NetworkPeerProtocol(
            new(NetworkProtocolRole.Client, Identity),
            (_, _) => ++sends == 1,
            disconnected.Add);

        var admitted = 0;
        protocol.PeerAdmitted += _ => admitted++;

        var connection = Connect(protocol, 1, NetworkConnectionDirection.Outbound);
        Receive(protocol, connection,
            new ProtocolMessage.AdmissionAccepted(Identity, new NetworkClientId(8)));

        Assert.Equal(0, admitted);
        Assert.False(protocol.TryGetClientId(connection.Id, out _));
        Assert.Equal(connection.Id, Assert.Single(disconnected));
        Assert.Empty(protocol.Peers);
    }

    [Fact]
    public void Client_RejectionAcknowledgesBeforeTransportClosure()
    {
        var (protocol, sent, disconnected) = Create(new(NetworkProtocolRole.Client, Identity));
        var rejected = new List<NetworkAdmissionReason>();
        protocol.PeerRejected += (_, reason) => rejected.Add(reason);

        var connection = Connect(protocol, 1, NetworkConnectionDirection.Outbound);
        Receive(protocol, connection, new ProtocolMessage.AdmissionRejected(
            NetworkAdmissionReason.ServerFull));
        Receive(protocol, connection, new ProtocolMessage.AdmissionRejected(
            NetworkAdmissionReason.ServerFull));

        Assert.Equal(NetworkAdmissionReason.ServerFull, Assert.Single(rejected));
        Assert.IsType<ProtocolMessage.CloseAck>(sent[^1]);
        Assert.Equal(2, sent.Count);
        Assert.Empty(disconnected);
        Assert.False(protocol.TryGetClientId(connection.Id, out _));

        protocol.OnTransportDisconnected(connection);
        Assert.Empty(protocol.Peers);
    }

    private static (
        NetworkPeerProtocol Protocol,
        List<ProtocolMessage> Sent,
        List<ConnectionId> Disconnected) Create(NetworkProtocolOptions options)
    {
        var sent = new List<ProtocolMessage>();
        var disconnected = new List<ConnectionId>();

        var protocol = new NetworkPeerProtocol(
            options,
            (_, packet) =>
            {
                sent.Add(ProtocolMessageSerializer.ReadPacket(packet));
                return true;
            },
            disconnected.Add);

        return (protocol, sent, disconnected);
    }

    private static NetworkConnection Connect(
        NetworkPeerProtocol protocol,
        ulong connectionId,
        NetworkConnectionDirection direction)
    {
        var connection = new NetworkConnection(
            new ConnectionId(connectionId),
            new NetworkEndpoint("127.0.0.1", 10000),
            direction)
        {
            State = NetworkConnectionState.Connected
        };

        protocol.OnTransportConnected(connection);
        return connection;
    }

    private static void Receive(
        NetworkPeerProtocol protocol,
        NetworkConnection connection,
        ProtocolMessage message) =>
        Assert.True(protocol.HandleControlPacket(
            connection.Id,
            ProtocolMessageSerializer.CreatePacket(message)));
}
