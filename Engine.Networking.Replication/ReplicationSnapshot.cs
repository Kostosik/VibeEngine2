using Engine.Core.Time;

namespace Engine.Networking.Replication;

/// <summary>
/// Immutable initial replication state shared
/// by a group of synchronizing peers.
/// </summary>
internal sealed class ReplicationSnapshot
{
    private readonly ReplicatedEntityState[] _states;
    private readonly CapturedReplicationFrame _frame;
    public ReplicationSnapshot(
        CapturedReplicationFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        ServerTick = frame.ServerTick;

        StateRestoreVersion =
            frame.StateRestoreVersion;

        EncodedBytes = frame.EncodedBytes;

        _states =
            new ReplicatedEntityState[frame.Count];

        frame.States.CopyTo(_states, 0);
    }

    public Tick ServerTick { get; }

    public ulong StateRestoreVersion { get; }

    public int EncodedBytes { get; }
    internal CapturedReplicationFrame Frame => _frame;
    public int Count => _states.Length;
    internal ReplicationEncodedStateCache GetEncodedStateCache()
    {
        return _frame.GetEncodedStateCache();
    }
    public ReplicatedEntityState GetState(int index)
    {
        return _states[index];
    }
}