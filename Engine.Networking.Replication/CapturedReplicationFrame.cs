using Engine.Core.Time;

namespace Engine.Networking.Replication;

internal sealed class CapturedReplicationFrame
{
    private readonly Dictionary<
        NetworkEntityId,
        ReplicatedEntityState> _states;
    private ReplicationEncodedStateCache?
    _encodedStates;
    public CapturedReplicationFrame(
        Tick serverTick,
        ulong stateRestoreVersion,
        Dictionary<
            NetworkEntityId,
            ReplicatedEntityState> states,
        int encodedBytes)
    {
        ServerTick = serverTick;

        StateRestoreVersion = stateRestoreVersion;

        _states = states;

        EncodedBytes = encodedBytes;
    }

    public Tick ServerTick { get; }

    public ulong StateRestoreVersion { get; }

    public int Count => _states.Count;

    public int EncodedBytes { get; }
    internal ReplicationEncodedStateCache GetEncodedStateCache()
    {
        return _encodedStates ??=
            new ReplicationEncodedStateCache(Count);
    }
    public Dictionary<
        NetworkEntityId,
        ReplicatedEntityState>.ValueCollection States =>
            _states.Values;

    public bool Contains(NetworkEntityId id)
    {
        return _states.ContainsKey(id);
    }

    public bool TryGetState(
        NetworkEntityId id,
        out ReplicatedEntityState? state)
    {
        return _states.TryGetValue(id, out state);
    }
}