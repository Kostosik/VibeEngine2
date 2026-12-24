using System.Diagnostics.CodeAnalysis;
using Engine.Networking.Connections;
using Engine.Networking.GameSessions.Participants;
using Engine.Networking.GameSessions.Sessions;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;

namespace Engine.Networking.GameSessions.Integration;

/// <summary>
/// Bridges server protocol admission and game membership.
/// Construct before accepting connections. Process pending admissions
/// on the owning application thread after NetworkSession.Update.
/// Does not own either session.
/// </summary>
public sealed class PeerMembershipAdapter : IDisposable
{
    private readonly NetworkSession _network;
    private readonly NetworkPeerProtocol _protocol;
    private readonly GameSession _game;
    private readonly Func<NetworkPeer, bool> _approve;
    private readonly Queue<(NetworkPeer Peer, NetworkClientId Client)> _pending = new();
    private bool _disposed;
    private bool _processing;

    public PeerMembershipAdapter(
        NetworkSession network,
        GameSession game,
        Func<NetworkPeer, bool> approve)
    {
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(approve);

        _protocol = network.Protocol ??
            throw new ArgumentException("A peer protocol is required.", nameof(network));

        if (_protocol.Role != NetworkProtocolRole.Server ||
            network.IsStarted || game.IsDisposed || game.BoundClientCount != 0)
        {
            throw new InvalidOperationException(
                "Membership requires an unstarted server and an unbound game session.");
        }

        _network = network;
        _game = game;
        _approve = approve;
        _protocol.PeerAdmitted += OnPeerAdmitted;
        _protocol.PeerLeft += OnPeerLeft;
    }

    public void ProcessPendingAdmissions()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_processing)
        {
            throw new InvalidOperationException("Admission processing is not reentrant.");
        }

        _processing = true;
        try
        {
            var count = _pending.Count;
            for (var i = 0; i < count && !_disposed; i++)
            {
                var (peer, client) = _pending.Dequeue();
                if (!IsCurrent(peer, client))
                {
                    continue;
                }

                bool approved;
                try
                {
                    approved = _approve(peer);
                }
                catch
                {
                    if (IsCurrent(peer, client))
                    {
                        _network.Disconnect(peer.ConnectionId);
                    }

                    throw;
                }

                if (_disposed || !IsCurrent(peer, client))
                {
                    continue;
                }

                if (approved)
                {
                    _game.AddRemoteParticipant(client);
                }
                else
                {
                    _network.Disconnect(peer.ConnectionId);
                }
            }
        }
        finally
        {
            _processing = false;
        }
    }

    public bool TryGetParticipant(
        ConnectionId connection,
        [NotNullWhen(true)] out GameSessionParticipant? participant)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_protocol.TryGetClientId(connection, out var client) &&
            _game.TryGetParticipantByClient(client, out participant) &&
            participant.HasNetworkBinding)
        {
            return true;
        }

        participant = null;
        return false;
    }

    private bool IsCurrent(NetworkPeer peer, NetworkClientId client) =>
        _protocol.TryGetPeer(peer.ConnectionId, out var current) &&
        ReferenceEquals(current, peer) &&
        peer.ClientId == client && client.IsValid;

    private void OnPeerAdmitted(NetworkPeer peer) =>
        _pending.Enqueue((peer, peer.ClientId));

    private void OnPeerLeft(NetworkPeer peer, NetworkClientId formerClient)
    {
        if (!_game.IsDisposed &&
            _game.TryGetParticipantByClient(formerClient, out var participant))
        {
            _game.RemoveParticipant(participant.Id);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _protocol.PeerAdmitted -= OnPeerAdmitted;
        _protocol.PeerLeft -= OnPeerLeft;
        _pending.Clear();
    }
}
