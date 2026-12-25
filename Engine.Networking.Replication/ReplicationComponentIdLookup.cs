using System.Text;

namespace Engine.Networking.Replication;

internal sealed class ReplicationComponentIdLookup
{
    private static readonly UTF8Encoding Utf8 =
        new(false, true);

    private readonly ReplicatedComponentRegistry _registry;

    private readonly Dictionary<int, List<Entry>>
        _entries = new();

    private int _registeredCount = -1;

    public ReplicationComponentIdLookup(
        ReplicatedComponentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _registry = registry;
    }

    public bool TryGet(
        ReadOnlySpan<byte> encodedId,
        out string id)
    {
        EnsureCurrent();

        var hash = GetHash(encodedId);

        if (_entries.TryGetValue(hash, out var entries))
        {
            foreach (var entry in entries)
            {
                if (encodedId.SequenceEqual(entry.EncodedId))
                {
                    id = entry.Id;

                    return true;
                }
            }
        }

        id = null!;

        return false;
    }

    private void EnsureCurrent()
    {
        var count = _registry.Ids.Count;

        if (_registeredCount == count)
        {
            return;
        }

        _entries.Clear();

        foreach (var id in _registry.Ids)
        {
            byte[] encodedId;

            try
            {
                encodedId = Utf8.GetBytes(id);
            }
            catch (EncoderFallbackException)
            {
                // Invalid UTF-16 identifiers cannot appear
                // in a valid replication packet.
                continue;
            }

            var hash = GetHash(encodedId);

            if (!_entries.TryGetValue(hash, out var entries))
            {
                entries = new List<Entry>();

                _entries.Add(hash, entries);
            }

            entries.Add(new Entry(id, encodedId));
        }

        _registeredCount = count;
    }

    private static int GetHash(ReadOnlySpan<byte> value)
    {
        unchecked
        {
            uint hash = 2166136261;

            foreach (var item in value)
            {
                hash ^= item;
                hash *= 16777619;
            }

            return (int)hash;
        }
    }

    private readonly record struct Entry(
        string Id,
        byte[] EncodedId);
}