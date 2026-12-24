namespace Engine.Networking.Replication;

/// <summary>
/// Sends a reliable snapshot confirmation
/// to the authoritative server.
/// Returns true when accepted by the transport.
/// </summary>
public delegate bool ReplicationConfirmationSender(
    ReadOnlyMemory<byte> payload);