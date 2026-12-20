namespace Engine.Networking.Protocol;

public sealed class NetworkProtocolOptions
{
    public const int MaximumControlPayloadBytes = 512;
    public const int MaximumAdmissionDataBytes = 256;

    public NetworkProtocolOptions(
        NetworkProtocolRole role,
        NetworkProtocolIdentity identity)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role));
        }

        if (!identity.IsValid)
        {
            throw new ArgumentException(
                "Protocol and application identity must be valid.",
                nameof(identity));
        }

        Role = role;
        Identity = identity;
    }

    public NetworkProtocolRole Role { get; }

    public NetworkProtocolIdentity Identity { get; }

    public TimeSpan HandshakeTimeout { get; init; } =
        TimeSpan.FromSeconds(10);

    public TimeSpan HeartbeatInterval { get; init; } =
        TimeSpan.FromSeconds(2);

    public TimeSpan HeartbeatTimeout { get; init; } =
        TimeSpan.FromSeconds(10);

    public TimeSpan GracefulCloseTimeout { get; init; } =
        TimeSpan.FromSeconds(2);

    public int MaxPendingPeers { get; init; } = 128;

    public int MaxAdmittedPeers { get; init; } = 64;

    public ReadOnlyMemory<byte> AdmissionData { get; init; }

    public Func<NetworkAdmissionRequest, NetworkAdmissionResult>?
        AdmissionPolicy { get; init; }

    internal void Validate()
    {
        if (HandshakeTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(HandshakeTimeout));
        }

        if (HeartbeatInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(HeartbeatInterval));
        }

        if (HeartbeatTimeout <= HeartbeatInterval)
        {
            throw new ArgumentOutOfRangeException(nameof(HeartbeatTimeout));
        }

        if (GracefulCloseTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(GracefulCloseTimeout));
        }

        if (MaxPendingPeers <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxPendingPeers));
        }

        if (MaxAdmittedPeers <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxAdmittedPeers));
        }

        if (AdmissionData.Length > MaximumAdmissionDataBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(AdmissionData));
        }

        if (Role == NetworkProtocolRole.Server &&
            !AdmissionData.IsEmpty)
        {
            throw new ArgumentException(
                "Admission data is only sent by clients.",
                nameof(AdmissionData));
        }

        if (Role == NetworkProtocolRole.Client &&
            AdmissionPolicy is not null)
        {
            throw new ArgumentException(
                "Admission policy is only evaluated by servers.",
                nameof(AdmissionPolicy));
        }
    }
}
