using Engine.Core.Time;
using Engine.ECS;
using Engine.Serialization.Binary;

namespace Engine.Networking.Replication;

/// <summary>
/// Processes an authoritative replication stream
/// on the owning application thread.
/// </summary>
public sealed class ClientReplicationService : IDisposable
{
    private readonly ClientReplicationOptions _options;

    private readonly ClientReplicationQueue _queue;

    private readonly ReplicationEnvelopeSerializer _serializer;

    private readonly ClientReplicaRegistry _replicas;

    private readonly ClientReplicationStream _stream;

    private Exception? _fault;

    private bool _updating;

    private bool _disposed;

    public ClientReplicationService(
        World world,
        NetworkEntityMap entityMap,
        ReplicationEntityService entityService,
        SerializationContext context,
        ClientReplicationOptions? options = null,
        ReplicationProtocolLimits? protocolLimits = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(entityMap);
        ArgumentNullException.ThrowIfNull(entityService);

        _options = options ??
            new ClientReplicationOptions();

        var limits = protocolLimits ??
            new ReplicationProtocolLimits();

        _options.Validate(limits);

        _queue = new ClientReplicationQueue(
            _options,
            limits);

        _serializer =
            new ReplicationEnvelopeSerializer(limits);

        _replicas = new ClientReplicaRegistry(
            world,
            entityMap,
            entityService,
            context);

        _stream = new ClientReplicationStream(
            _replicas,
            limits);
    }

    public ClientReplicationState State =>
        _fault is not null
            ? ClientReplicationState.Faulted
            : _stream.State;

    public Exception? Fault => _fault;

    public ulong Epoch => _stream.Epoch;

    public ulong LastSequence => _stream.LastSequence;

    public Tick LastServerTick => _stream.LastServerTick;

    public int ReplicaCount => _replicas.Count;

    public int PendingPackets => _queue.Count;

    public int PendingBytes => _queue.PendingBytes;

    public bool IsReady =>
        State == ClientReplicationState.Ready;

    public void Begin()
    {
        EnsureAvailable();

        if (_fault is not null)
        {
            throw new InvalidOperationException(
                "Faulted replication must be disconnected " +
                "before starting a new stream.");
        }

        _stream.Begin();
    }

    /// <summary>
    /// Copies an incoming packet into the bounded queue.
    /// Does not deserialize or mutate World.
    /// </summary>
    public bool EnqueuePacket(
        ReadOnlySpan<byte> payload)
    {
        EnsureAvailable();

        if (State is
            ClientReplicationState.Disconnected or
            ClientReplicationState.Faulted)
        {
            return false;
        }

        var result = _queue.TryEnqueue(payload);

        if (result == ReplicationEnqueueResult.Accepted)
        {
            return true;
        }

        SetFault(
            new InvalidDataException(
                $"Replication packet rejected: {result}."));

        return false;
    }

    /// <summary>
    /// Applies pending packets within the configured budget.
    /// Returns the number of successfully processed packets.
    /// </summary>
    public int Update()
    {
        EnsureAvailable();

        if (State == ClientReplicationState.Disconnected)
        {
            return 0;
        }

        _updating = true;

        try
        {
            if (!_replicas.IsWorldStateCurrent)
            {
                SetFault(
                    new InvalidOperationException(
                        "World state was restored."));
            }

            if (_fault is not null)
            {
                CleanupFaultedStream();

                return 0;
            }

            var processedPackets = 0;

            var processedBytes = 0;

            while (processedPackets <
                       _options.MaxPacketsPerUpdate &&
                   _queue.TryPeekSize(out var size))
            {
                if (size >
                    _options.MaxBytesPerUpdate -
                    processedBytes)
                {
                    break;
                }

                if (!_queue.TryDequeue(out var payload))
                {
                    break;
                }

                try
                {
                    var envelope =
                        _serializer.Deserialize(payload.Span);

                    _stream.Apply(envelope);
                }
                catch (Exception exception)
                {
                    SetFault(exception);

                    CleanupFaultedStream();

                    break;
                }

                processedPackets++;

                processedBytes += payload.Length;
            }

            return processedPackets;
        }
        finally
        {
            _updating = false;
        }
    }

    public void Disconnect()
    {
        EnsureAvailable();

        DisconnectCore();
    }

    private void DisconnectCore()
    {
        _queue.Clear();

        try
        {
            _stream.Disconnect();

            _fault = null;
        }
        catch (Exception exception)
        {
            SetFault(exception);

            throw;
        }
    }

    private void SetFault(Exception exception)
    {
        _fault ??= exception;

        _queue.Clear();
    }

    private void CleanupFaultedStream()
    {
        if (!_replicas.IsWorldStateCurrent)
        {
            // Old entity IDs cannot safely be used
            // after restoring World.
            return;
        }

        if (_stream.State ==
            ClientReplicationState.Disconnected)
        {
            return;
        }

        try
        {
            _stream.Disconnect();
        }
        catch (Exception exception)
        {
            _fault = new AggregateException(
                _fault!,
                exception);
        }
    }

    private void EnsureAvailable()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        if (_updating)
        {
            throw new InvalidOperationException(
                "Client replication operations " +
                "cannot be reentrant.");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        EnsureAvailable();

        try
        {
            DisconnectCore();
        }
        finally
        {
            _disposed = true;
        }
    }
}