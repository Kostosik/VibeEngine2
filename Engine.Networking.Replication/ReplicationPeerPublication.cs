namespace Engine.Networking.Replication;

internal sealed class ReplicationPeerPublication
{
    private readonly List<PlannedReplicationOperation>
        _operations = new();

    private int _cursor;
    public CapturedReplicationFrame? Frame { get; private set; }

    public long StartedAt { get; private set; }
    public bool IsActive { get; private set; }

    public bool IsCompleted =>
        IsActive && _cursor == _operations.Count;

    public int RemainingCount =>
        _operations.Count - _cursor;

    public void Begin(
    CapturedReplicationFrame frame,
    ReplicationPeerState peer,
    ReplicationOperationPlanner planner,
    long startedAt)
    {
        if (IsActive)
        {
            throw new InvalidOperationException(
                "Publication is already active.");
        }

        planner.Build(
            frame,
            peer,
            _operations);

        Frame = frame;
        StartedAt = startedAt;

        _cursor = 0;

        IsActive = true;
    }

    public bool TryPeek(
        out PlannedReplicationOperation operation)
    {
        if (!IsActive ||
            _cursor >= _operations.Count)
        {
            operation = default;

            return false;
        }

        operation = _operations[_cursor];

        return true;
    }

    public void Advance()
    {
        if (!IsActive ||
            _cursor >= _operations.Count)
        {
            throw new InvalidOperationException(
                "No pending replication operation.");
        }

        // Release the reference to the sent entity state.
        _operations[_cursor] = default;

        _cursor++;
    }

    public void Clear()
    {
        _operations.Clear();

        _cursor = 0;

        Frame = null;
        StartedAt = 0;

        IsActive = false;
    }
}