using Engine.Networking.Connections;
using Engine.Networking.Protocol;

namespace Engine.Tests.Networking.Protocol;

public sealed class NetworkProtocolContractsTests
{
    private static readonly NetworkProtocolIdentity Identity =
        new(NetworkProtocolIdentity.CurrentProtocolVersion, Guid.NewGuid(), 1);

    [Fact]
    public void AdmissionResult_DefaultDeniesAndAcceptRequiresExplicitDecision()
    {
        var unspecified = default(NetworkAdmissionResult);

        Assert.False(unspecified.IsAccepted);
        Assert.Equal(NetworkAdmissionReason.AdmissionDenied, unspecified.Reason);
        Assert.Equal(
            unspecified,
            NetworkAdmissionResult.Reject(NetworkAdmissionReason.AdmissionDenied));

        var accepted = NetworkAdmissionResult.Accept();
        Assert.True(accepted.IsAccepted);
        Assert.Equal(NetworkAdmissionReason.None, accepted.Reason);

        var rejected = NetworkAdmissionResult.Reject(NetworkAdmissionReason.ServerFull);
        Assert.False(rejected.IsAccepted);
        Assert.Equal(NetworkAdmissionReason.ServerFull, rejected.Reason);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NetworkAdmissionResult.Reject(NetworkAdmissionReason.None));
    }

    [Fact]
    public void Peer_HidesReservedClientIdUntilAdmittedAndAfterClosing()
    {
        var connection = new NetworkConnection(
            new ConnectionId(4),
            new NetworkEndpoint("127.0.0.1", 10000),
            NetworkConnectionDirection.Inbound)
        {
            State = NetworkConnectionState.Connected
        };

        var peer = new NetworkPeer(connection)
        {
            ReservedClientId = new NetworkClientId(42)
        };

        Assert.False(peer.ClientId.IsValid);
        peer.State = NetworkPeerState.AwaitingConfirmation;
        Assert.False(peer.ClientId.IsValid);

        peer.State = NetworkPeerState.Admitted;
        Assert.Equal(new NetworkClientId(42), peer.ClientId);

        peer.State = NetworkPeerState.Closing;
        Assert.False(peer.ClientId.IsValid);

        peer.State = NetworkPeerState.Closed;
        Assert.False(peer.ClientId.IsValid);
    }

    [Fact]
    public void Options_ValidateDefaultsAndRejectInvalidConfiguration()
    {
        new NetworkProtocolOptions(NetworkProtocolRole.Client, Identity).Validate();
        new NetworkProtocolOptions(NetworkProtocolRole.Server, Identity).Validate();

        Assert.Throws<ArgumentException>(() =>
            new NetworkProtocolOptions(NetworkProtocolRole.Client, default));

        var invalidHeartbeat = new NetworkProtocolOptions(
            NetworkProtocolRole.Client, Identity)
        {
            HeartbeatInterval = TimeSpan.FromSeconds(10),
            HeartbeatTimeout = TimeSpan.FromSeconds(10)
        };

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            invalidHeartbeat.Validate());

        var invalidAdmissionData = new NetworkProtocolOptions(
            NetworkProtocolRole.Client, Identity)
        {
            AdmissionData = new byte[NetworkProtocolOptions.MaximumAdmissionDataBytes + 1]
        };

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            invalidAdmissionData.Validate());

        var invalidLimit = new NetworkProtocolOptions(
            NetworkProtocolRole.Server, Identity)
        {
            MaxPendingPeers = 0
        };

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            invalidLimit.Validate());
    }
}
