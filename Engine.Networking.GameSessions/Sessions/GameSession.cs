using System.Diagnostics.CodeAnalysis;
using Engine.Networking.GameSessions.Participants;
using Engine.Networking.Protocol;
using Engine.ECS;
using Engine.ECS.Entities;
using Engine.Networking.GameSessions.Ownership;

namespace Engine.Networking.GameSessions.Sessions;

/// <summary>
/// Manages participants and their network bindings
/// within a single game session.
/// All operations must run on the owning application thread.
/// </summary>
public sealed class GameSession : IDisposable
{
    private readonly Dictionary<ParticipantId, GameSessionParticipant>
        _participants = new();

    private readonly Dictionary<NetworkClientId, GameSessionParticipant>
        _clientBindings = new();
    private readonly EntityOwnershipRegistry
    _ownership = new();
    private ulong _lastParticipantId;
    private ulong _lastBindingVersion;
    private bool _disposed;
    private readonly World _world;
    private ulong _observedStateRestoreVersion;
    internal ulong StateRestoreVersion =>
    _world.StateRestoreVersion;

    internal event Action<ParticipantId>? ParticipantInvalidated;
    public GameSession(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _world = world;
        _observedStateRestoreVersion = world.StateRestoreVersion;
        _world.EntityDestroyed += OnEntityDestroyed;
    }

    public int OwnedEntityCount
    {
        get
        {
            if (!_disposed)
            {
                SynchronizeOwnership();
            }

            return _ownership.Count;
        }
    }

    public int ParticipantCount =>
        _participants.Count;

    public int BoundClientCount =>
        _clientBindings.Count;

    public bool IsDisposed =>
        _disposed;

    public GameSessionParticipant AddLocalParticipant()
    {
        ThrowIfDisposed();

        return AddParticipant(
            ParticipantKind.Local,
            NetworkClientId.Invalid);
    }

    /// <summary>
    /// Adds a remote participant after the application
    /// has approved game session admission.
    /// </summary>
    public GameSessionParticipant AddRemoteParticipant(
        NetworkClientId clientId)
    {
        ThrowIfDisposed();

        if (!clientId.IsValid)
        {
            throw new ArgumentException(
                "Network client ID must be valid.",
                nameof(clientId));
        }

        if (_clientBindings.ContainsKey(clientId))
        {
            throw new InvalidOperationException(
                "Network client is already bound to a participant.");
        }

        return AddParticipant(
            ParticipantKind.Remote,
            clientId);
    }

    /// <summary>Revokes a remote binding while retaining membership and ownership.</summary>
    public bool DisconnectParticipant(NetworkClientId clientId)
    {
        ThrowIfDisposed();

        if (!_clientBindings.Remove(clientId, out var participant))
        {
            return false;
        }

        participant.ClientId = NetworkClientId.Invalid;
        participant.State = ParticipantState.Disconnected;

        ParticipantInvalidated?.Invoke(participant.Id);

        return true;
    }

    /// <summary>
    /// Rebinds a disconnected participant. The trusted application must
    /// independently authorize the new client before calling this method.
    /// </summary>
    public bool TryResumeParticipant(
        ParticipantId participantId,
        NetworkClientId clientId)
    {
        ThrowIfDisposed();

        if (!clientId.IsValid ||
            _clientBindings.ContainsKey(clientId) ||
            !_participants.TryGetValue(participantId, out var participant) ||
            participant.Kind != ParticipantKind.Remote ||
            participant.State != ParticipantState.Disconnected)
        {
            return false;
        }

        var version = AllocateBindingVersion();
        _clientBindings.Add(clientId, participant);
        participant.BindingVersion = version;
        participant.ClientId = clientId;
        participant.State = ParticipantState.Active;
        return true;
    }

    public bool TryGetParticipant(
        ParticipantId participantId,
        [NotNullWhen(true)] out GameSessionParticipant? participant)
    {
        ThrowIfDisposed();

        return _participants.TryGetValue(
            participantId,
            out participant);
    }

    public bool TryGetParticipantByClient(
        NetworkClientId clientId,
        [NotNullWhen(true)] out GameSessionParticipant? participant)
    {
        ThrowIfDisposed();

        return _clientBindings.TryGetValue(
            clientId,
            out participant);
    }
    public bool GrantOwnership(
    ParticipantId participantId,
    EntityId entity)
    {
        ThrowIfDisposed();
        SynchronizeOwnership();

        if (!entity.IsValid ||
            !_participants.ContainsKey(participantId) ||
            !_world.Exists(entity))
        {
            return false;
        }

        return _ownership.Grant(
            participantId,
            entity);
    }

    public bool RevokeOwnership(
        EntityId entity)
    {
        ThrowIfDisposed();
        SynchronizeOwnership();

        return _ownership.Revoke(entity);
    }

    public bool TransferOwnership(
        EntityId entity,
        ParticipantId newOwner)
    {
        ThrowIfDisposed();
        SynchronizeOwnership();

        if (!_participants.ContainsKey(newOwner) ||
            !_world.Exists(entity))
        {
            return false;
        }

        return _ownership.Transfer(
            entity,
            newOwner);
    }

    public bool IsOwner(
        ParticipantId participantId,
        EntityId entity)
    {
        ThrowIfDisposed();
        SynchronizeOwnership();

        return _ownership.IsOwner(participantId, entity) &&
               _world.Exists(entity);
    }

    public bool TryGetOwner(
        EntityId entity,
        out ParticipantId participantId)
    {
        ThrowIfDisposed();
        SynchronizeOwnership();

        if (_ownership.TryGetOwner(entity, out participantId) &&
            _world.Exists(entity))
        {
            return true;
        }

        participantId = ParticipantId.Invalid;
        return false;
    }

    public int GetOwnedEntityCount(
        ParticipantId participantId)
    {
        ThrowIfDisposed();
        SynchronizeOwnership();

        return _ownership.GetOwnedEntityCount(
            participantId);
    }

    /// <summary>
    /// Appends owned entities to the destination collection.
    /// The destination is not cleared and ordering is unspecified.
    /// </summary>
    public void CopyOwnedEntities(
        ParticipantId participantId,
        ICollection<EntityId> destination)
    {
        ThrowIfDisposed();
        SynchronizeOwnership();

        ArgumentNullException.ThrowIfNull(destination);

        _ownership.CopyOwnedEntities(
            participantId,
            destination);
    }
    public bool RemoveParticipant(
    ParticipantId participantId)
    {
        ThrowIfDisposed();
        SynchronizeOwnership();

        if (!_participants.Remove(
                participantId,
                out var participant))
        {
            return false;
        }

        _ownership.RevokeAll(participantId);

        MarkRemoved(participant);

        ParticipantInvalidated?.Invoke(participantId);

        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _world.EntityDestroyed -= OnEntityDestroyed;

        foreach (var participant in _participants.Values)
        {
            participant.ClientId = NetworkClientId.Invalid;
            participant.State = ParticipantState.Removed;
        }

        _ownership.Clear();
        _clientBindings.Clear();
        _participants.Clear();
    }

    private GameSessionParticipant AddParticipant(
        ParticipantKind kind,
        NetworkClientId clientId)
    {
        var participantId = AllocateParticipantId();

        var participant = new GameSessionParticipant(
            participantId,
            kind,
            clientId);

        _participants.Add(participantId, participant);

        try
        {
            if (clientId.IsValid)
            {
                participant.BindingVersion = AllocateBindingVersion();
                _clientBindings.Add(clientId, participant);
            }
        }
        catch
        {
            _participants.Remove(participantId);
            throw;
        }

        return participant;
    }

    private ulong AllocateBindingVersion()
    {
        if (_lastBindingVersion == ulong.MaxValue)
        {
            throw new InvalidOperationException("Binding version space exhausted.");
        }

        return ++_lastBindingVersion;
    }

    private ParticipantId AllocateParticipantId()
    {
        if (_lastParticipantId == ulong.MaxValue)
        {
            throw new InvalidOperationException(
                "Participant ID space has been exhausted.");
        }

        return new ParticipantId(++_lastParticipantId);
    }

    private void MarkRemoved(
        GameSessionParticipant participant)
    {
        if (participant.ClientId.IsValid)
        {
            _clientBindings.Remove(participant.ClientId);
        }

        participant.ClientId = NetworkClientId.Invalid;
        participant.State = ParticipantState.Removed;
    }

    private void SynchronizeOwnership()
    {
        var currentVersion = _world.StateRestoreVersion;
        if (_observedStateRestoreVersion == currentVersion)
        {
            return;
        }

        _ownership.Clear();
        _observedStateRestoreVersion = currentVersion;
    }

    private void OnEntityDestroyed(EntityId entity)
    {
        if (_disposed)
        {
            return;
        }

        SynchronizeOwnership();
        _ownership.Revoke(entity);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }
}