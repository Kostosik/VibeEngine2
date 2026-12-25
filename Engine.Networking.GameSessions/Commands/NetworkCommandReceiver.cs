using Engine.Core.Replays;
using Engine.Networking.Connections;
using Engine.Networking.GameSessions.Integration;
using Engine.Networking.Packets;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;
using Engine.Networking.Simulation;

namespace Engine.Networking.GameSessions.Commands;

/// <summary>
/// Receives bounded authoritative command envelopes.
/// Must be used on the owning application thread.
/// </summary>
public sealed class NetworkCommandReceiver : IDisposable
{
    private readonly Func<ConnectionId, bool>? _canReceiveCommands;
    private readonly NetworkSession _session;

    private readonly PeerMembershipAdapter _membership;

    private readonly ServerCommandIngress _ingress;

    private readonly ReplayCommandRegistry _registry;

    private readonly NetworkCommandLimits _limits;

    private readonly NetworkCommandRateLimits _rateLimits;

    private readonly TimeProvider _timeProvider;

    private readonly Dictionary<ConnectionId, CommandRateBudget>
        _connectionBudgets = new();

    private CommandRateBudget _sessionBudget;

    private bool _disposed;

    public NetworkCommandReceiver(
        NetworkSession session,
        PeerMembershipAdapter membership,
        ServerCommandIngress ingress,
        ReplayCommandRegistry registry,
        NetworkCommandLimits? limits = null,
        NetworkCommandRateLimits? rateLimits = null,
        TimeProvider? timeProvider = null,
        Func<ConnectionId, bool>? canReceiveCommands = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(membership);
        ArgumentNullException.ThrowIfNull(ingress);
        ArgumentNullException.ThrowIfNull(registry);

        if (session.Protocol?.Role != NetworkProtocolRole.Server)
        {
            throw new ArgumentException(
                "Command receiver requires a server protocol.",
                nameof(session));
        }

        _session = session;
        _membership = membership;
        _ingress = ingress;
        _registry = registry;
        _canReceiveCommands = canReceiveCommands;
        _limits = limits ?? new NetworkCommandLimits();

        _rateLimits =
            rateLimits ?? new NetworkCommandRateLimits();

        _timeProvider =
            timeProvider ?? TimeProvider.System;

        _rateLimits.Validate();

        if (_limits.MaxPayloadBytes <= 0 ||
            _limits.MaxCommandsPerBatch <= 0)
        {
            throw new ArgumentException(
                "Invalid command serialization limits.",
                nameof(limits));
        }

        _sessionBudget = new CommandRateBudget(
            _rateLimits.MaxPacketsPerSecond,
            _rateLimits.MaxBytesPerSecond,
            _timeProvider.GetTimestamp());

        _session.PacketReceived += OnPacketReceived;

        _session.ConnectionDisconnected +=
            OnConnectionDisconnected;
    }

    private void OnPacketReceived(
        ConnectionId connection,
        NetworkPacket packet)
    {
        if (_disposed ||
            packet.Id != NetworkCommandSender.EnvelopePacketId)
        {
            return;
        }

        if (!_membership.TryGetParticipant(
                connection,
                out _))
        {
            return;
        }

        if (!TryConsumeBudget(
                connection,
                packet.Payload.Length))
        {
            return;
        }

        if (_canReceiveCommands is not null &&
    !_canReceiveCommands(connection))
        {
            return;
        }

        if (packet.Channel != NetworkChannel.Reliable ||
            packet.Payload.IsEmpty ||
            packet.Payload.Length > _limits.MaxPayloadBytes)
        {
            return;
        }

        NetworkCommandEnvelope envelope;

        try
        {
            envelope =
                NetworkCommandEnvelopeSerializer.Deserialize(
                    packet.Payload,
                    _registry,
                    _limits);
        }
        catch (InvalidDataException)
        {
            return;
        }

        _ingress.SubmitRemote(
            connection,
            envelope);
    }

    private bool TryConsumeBudget(
        ConnectionId connection,
        int payloadBytes)
    {
        var timestamp =
            _timeProvider.GetTimestamp();

        var frequency =
            _timeProvider.TimestampFrequency;

        if (!_connectionBudgets.TryGetValue(
                connection,
                out var budget))
        {
            budget = new CommandRateBudget(
                _rateLimits.MaxPacketsPerSecondPerConnection,
                _rateLimits.MaxBytesPerSecondPerConnection,
                timestamp);
        }

        var connectionAccepted = budget.TryConsume(
            payloadBytes,
            _rateLimits.MaxPacketsPerSecondPerConnection,
            _rateLimits.MaxBytesPerSecondPerConnection,
            timestamp,
            frequency);

        _connectionBudgets[connection] = budget;

        if (!connectionAccepted)
        {
            return false;
        }

        return _sessionBudget.TryConsume(
            payloadBytes,
            _rateLimits.MaxPacketsPerSecond,
            _rateLimits.MaxBytesPerSecond,
            timestamp,
            frequency);
    }

    private void OnConnectionDisconnected(
        NetworkConnection connection)
    {
        _connectionBudgets.Remove(connection.Id);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _session.PacketReceived -= OnPacketReceived;

        _session.ConnectionDisconnected -=
            OnConnectionDisconnected;

        _connectionBudgets.Clear();
    }
}