namespace Engine.Networking.Replication;

/// <summary>
/// Stores encoded entity bodies belonging to
/// a single captured replication frame.
/// Used on the owning application thread.
/// </summary>
internal sealed class ReplicationEncodedStateCache
{
    private readonly Dictionary<
        ReplicatedEntityState,
        byte[]> _states;

    public ReplicationEncodedStateCache(
        int capacity)
    {
        _states = new Dictionary<
            ReplicatedEntityState,
            byte[]>(
                capacity,
                ReferenceEqualityComparer.Instance);
    }

    public bool TryGet(
        ReplicatedEntityState state,
        out byte[]? encodedState)
    {
        return _states.TryGetValue(
            state,
            out encodedState);
    }

    public byte[] Encode(
        ReplicatedEntityState state,
        int envelopeSize,
        ReplicationEnvelopeSerializer serializer)
    {
        var encodedState =
            serializer.EncodeValidatedEntityState(
                state,
                envelopeSize);

        _states.Add(state, encodedState);

        return encodedState;
    }
}