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
/// Does not own either session. The resume resolver must authenticate the\n/// requested participant independently; returning Invalid requests a new member.\n/// Retention is opt-in and evaluated before pending admissions. Dispose the\n/// adapter only during composition shutdown, before disposing the game session.
/// </summary>
public sealed class PeerMembershipAdapter : IDisposable
{
    private readonly NetworkSession _network;
    private readonly NetworkPeerProtocol _protocol;
    private readonly GameSession _game;
    private readonly Func<NetworkPeer, bool> _approve;
    private readonly Func<NetworkPeer, ParticipantId>? _resolveResume;
    private readonly Func<GameSessionParticipant, bool>? _retain;
    private readonly Queue<GameSessionParticipant> _departures = new();
    private readonly Queue<(NetworkPeer Peer, NetworkClientId Client)> _pending = new();
    private bool _disposed;
    private bool _processing;

    public PeerMembershipAdapter(
        NetworkSession network,
        GameSession game,
        Func<NetworkPeer, bool> approve,
        Func<NetworkPeer, ParticipantId>? resolveResume = null,
        Func<GameSessionParticipant, bool>? retain = null)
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
        _resolveResume = resolveResume;
        _retain = retain;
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
            while (_departures.TryDequeue(out var departed))
            {
                if (departed.State != ParticipantState.Disconnected)
                {
                    continue;
                }

                bool retain = false;
                try
                {
                    retain = _retain?.Invoke(departed) == true;
                }
                finally
                {
                    if (!retain && !_game.IsDisposed &&
                        departed.State == ParticipantState.Disconnected)
                    {
                        _game.RemoveParticipant(departed.Id);
                    }
                }
            }

            var count = _pending.Count;
            for (var i = 0; i < count && !_disposed; i++)
            {
                var (peer, client) = _pending.Dequeue();
                if (!IsCurrent(peer, client))
                {
                    continue;
                }

                try
                {
                    var approved = _approve(peer);
                    var resume = ParticipantId.Invalid;
                    if (approved && !_disposed && IsCurrent(peer, client))
                    {
                        resume = _resolveResume?.Invoke(peer) ?? ParticipantId.Invalid;
                    }

                    if (!IsCurrent(peer, client))
                    {
                        continue;
                    }

                    if (_disposed || _game.IsDisposed || !approved)
                    {
                        RejectAdmission(peer, client);
                        continue;
                    }

                    if (!resume.IsValid)
                    {
                        _game.AddRemoteParticipant(client);
                    }
                    else if (!_game.TryResumeParticipant(resume, client))
                    {
                        RejectAdmission(peer, client);
                    }
                }
                catch (Exception admissionError)
                {
                    try
                    {
                        RejectAdmission(peer, client);
                    }
                    catch (Exception cleanupError)
                    {
                        throw new AggregateException(
                            "Game admission and cleanup failed.",
                            admissionError, cleanupError);
                    }

                    throw;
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
        if (!_game.IsDisposed &&
            _protocol.TryGetClientId(connection, out var client) &&
            _game.TryGetParticipantByClient(client, out participant) &&
            participant.HasNetworkBinding)
        {
            return true;
        }

        participant = null;
        return false;
    }

    private void RejectAdmission(NetworkPeer peer, NetworkClientId client)
    {
        try
        {
            if (!_game.IsDisposed &&
                _game.TryGetParticipantByClient(client, out var participant))
            {
                _game.DisconnectParticipant(client);
                _game.RemoveParticipant(participant.Id);
            }
        }
        finally
        {
            if (IsCurrent(peer, client))
            {
                _network.Disconnect(peer.ConnectionId);
            }
        }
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
            _game.DisconnectParticipant(formerClient);
            _departures.Enqueue(participant);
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
        _departures.Clear();
    }
}
