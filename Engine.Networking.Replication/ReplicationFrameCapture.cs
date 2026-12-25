using Engine.Core.Time;
using Engine.ECS;
using Engine.ECS.Entities;
using Engine.Serialization.Binary;
using System.Buffers;

namespace Engine.Networking.Replication;

/// <summary>
/// Captures a complete replication frame from World.
/// Used on the owning application thread.
/// </summary>
internal sealed class ReplicationFrameCapture
{
    private readonly World _world;

    private readonly NetworkEntityMap _entityMap;

    private readonly ReplicationStateService _stateService;

    private readonly SerializationContext _context;

    private readonly ServerReplicationOptions _options;

    private readonly ReplicationEnvelopeSerializer _serializer;

    private readonly ArrayBufferWriter<byte>
    _serializationBuffer = new(256);

    private readonly List<ReplicatedComponentState>
    _components = new();

    private readonly List<(
        EntityId Entity,
        NetworkEntityId NetworkId)> _mappings = new();

    public ReplicationFrameCapture(
        World world,
        NetworkEntityMap entityMap,
        ReplicationStateService stateService,
        SerializationContext context,
        ServerReplicationOptions options,
        ReplicationProtocolLimits protocolLimits)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(entityMap);
        ArgumentNullException.ThrowIfNull(stateService);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(protocolLimits);

        options.Validate(protocolLimits);

        _world = world;
        _entityMap = entityMap;
        _stateService = stateService;
        _context = context;
        _options = options;

        _serializer =
            new ReplicationEnvelopeSerializer(
                protocolLimits);
    }

    public CapturedReplicationFrame Capture(
        Tick serverTick)
    {
        var restoreVersion =
            _world.StateRestoreVersion;

        if (_entityMap.Count >
            _options.MaxReplicatedEntities)
        {
            throw new InvalidOperationException(
                "Replicated entity limit exceeded.");
        }

        _entityMap.CopyMappingsTo(_mappings);

        try
        {
            var states = new Dictionary<
                NetworkEntityId,
                ReplicatedEntityState>(
                    _mappings.Count);

            var encodedBytes = 0;

            foreach (var mapping in _mappings)
            {
                ValidateMapping(
                    mapping.Entity,
                    mapping.NetworkId);

                var state = _stateService.Capture(
                    _world,
                    _entityMap,
                    mapping.Entity,
                    _context,
                    _serializationBuffer,
                    _components);

                var envelope =
                    new ReplicationEnvelope(
                        1,
                        1,
                        serverTick,
                        ReplicationStreamOperation.Spawn,
                        state);

                var size =
                    _serializer.GetEncodedSize(envelope);

                if (size >
                    _options.MaxCapturedBytes -
                    encodedBytes)
                {
                    throw new InvalidOperationException(
                        "Replication capture byte " +
                        "limit exceeded.");
                }

                states.Add(mapping.NetworkId, state);

                encodedBytes += size;
            }

            if (_world.StateRestoreVersion !=
                restoreVersion)
            {
                throw new InvalidOperationException(
                    "World was restored during " +
                    "replication capture.");
            }

            return new CapturedReplicationFrame(
                serverTick,
                restoreVersion,
                states,
                encodedBytes);
        }
        finally
        {
            _mappings.Clear();
        }
    }

    private void ValidateMapping(
        EntityId entity,
        NetworkEntityId networkId)
    {
        if (!_world.Exists(entity))
        {
            throw new InvalidOperationException(
                $"Mapped entity '{entity}' does not exist.");
        }

        if (!_world.Has<NetworkIdentity>(entity) ||
            _world.GetReadOnly<NetworkIdentity>(entity).Id
                != networkId)
        {
            throw new InvalidOperationException(
                $"Network identity for entity '{entity}' " +
                "is inconsistent.");
        }
    }
}