using Engine.Jobs.Jobs;
using Engine.Jobs.Scheduling;
using Engine.Worlds.Spatial;

namespace Engine.Worlds.Chunks;

public sealed class ChunkStreamingService
{
    private readonly World _world;

    private readonly ChunkStreamingPolicy _policy;

    private readonly IChunkLoader _loader;

    private readonly JobScheduler _scheduler;
    private ChunkStreamingRequest? _currentRequest;

    private bool _applySimulationPolicy;
    private readonly Dictionary<
        ChunkPosition,
        PendingLoad> _pendingLoads =
        new();

    public ChunkStreamingService(
        World world,
        ChunkStreamingPolicy policy,
        IChunkLoader loader,
        JobScheduler scheduler)
    {
        ArgumentNullException.ThrowIfNull(
            world);

        ArgumentNullException.ThrowIfNull(
            policy);

        ArgumentNullException.ThrowIfNull(
            loader);

        ArgumentNullException.ThrowIfNull(
            scheduler);

        _world =
            world;

        _policy =
            policy;

        _loader =
            loader;

        _scheduler =
            scheduler;
    }

    public int PendingLoadCount =>
        _pendingLoads.Count;

    public ChunkStreamingRequest Update(
    ChunkStreamingInterest interest)
    {
        return UpdateCore(
            new[] { interest },
            Array.Empty<ChunkPosition>(),
            applySimulationPolicy: interest.Policy.HasValue);
    }

    public ChunkStreamingRequest Update(
        IEnumerable<ChunkStreamingInterest> interests)
    {
        return Update(
            interests,
            Array.Empty<ChunkPosition>());
    }

    public ChunkStreamingRequest Update(
        IEnumerable<ChunkStreamingInterest> interests,
        IEnumerable<ChunkPosition> pinnedChunks)
    {
        return UpdateCore(
            interests,
            pinnedChunks,
            applySimulationPolicy: true);
    }

    private ChunkStreamingRequest UpdateCore(
        IEnumerable<ChunkStreamingInterest> interests,
        IEnumerable<ChunkPosition> pinnedChunks,
        bool applySimulationPolicy)
    {
        var request = _policy.Evaluate(
            interests,
            pinnedChunks,
            _currentRequest);

        _currentRequest = request;
        _applySimulationPolicy = applySimulationPolicy;

        CompleteFinishedLoads();

        foreach (var position in request.ResidentChunks)
        {
            EnsureLoading(position);
        }

        ApplyInterest(request);

        UnloadNonResident(request);

        return request;
    }

    private void UnloadNonResident(
    ChunkStreamingRequest request)
    {
        var resident =
            new HashSet<ChunkPosition>(
                request.ResidentChunks);

        foreach (var record in
                 _world.Chunks.Records.ToArray())
        {
            if (record.Lifecycle.Residency !=
                ChunkResidencyState.Loaded)
            {
                continue;
            }

            var position =
                record.Lifecycle.Position;

            if (resident.Contains(
                    position))
            {
                continue;
            }

            if (!_world.SpatialIndex
                    .GetEntities(position)
                    .IsEmpty)
            {
                continue;
            }

            _world.UnloadChunk(
                position);
        }
    }

    public void FlushLoads()
    {
        Exception? failure = null;

        foreach (var pending in _pendingLoads.Values.ToArray())
        {
            try
            {
                _scheduler.Wait(pending.Handle);
            }
            catch (Exception exception)
            {
                failure ??= exception;
            }
        }

        try
        {
            CompleteFinishedLoads();
        }
        catch (Exception exception)
        {
            failure ??= exception;
        }
        if (_currentRequest is not null)
        {
            try
            {
                ApplyInterest(_currentRequest);

                UnloadNonResident(_currentRequest);
            }
            catch (Exception exception)
            {
                failure ??= exception;
            }
        }
        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo
                .Capture(failure)
                .Throw();
        }
    }

    private void EnsureLoading(
        ChunkPosition position)
    {
        if (_pendingLoads.ContainsKey(
                position))
        {
            return;
        }

        var recordCreated =
            false;

        if (!_world.Chunks.TryGet(
                position,
                out var record))
        {
            record =
                _world.Chunks.RegisterUnloaded(
                    position);

            recordCreated =
                true;
        }

        if (record is null)
        {
            throw new InvalidOperationException(
                $"Chunk record for '{position}' is null.");
        }

        var residency =
            record.Lifecycle.Residency;

        if (residency ==
            ChunkResidencyState.Loaded)
        {
            return;
        }

        if (residency !=
            ChunkResidencyState.Unloaded)
        {
            throw new InvalidOperationException(
                $"Chunk '{position}' is in residency state '{residency}' " +
                "and cannot start loading.");
        }

        record.Lifecycle.BeginLoading();

        var result =
            new ChunkLoadResult();

        var job =
new ChunkLoadJob(
    _loader,
    _world.ChunkPersistence,
    position,
    _world.ChunkSize,
    result);

        var handle =
            _scheduler.Schedule(
                job);

        _pendingLoads.Add(
            position,
            new PendingLoad(
                record,
                recordCreated,
                result,
                handle));
    }

    private void CompleteFinishedLoads()
    {
        Exception? failure = null;
        foreach (var pair in _pendingLoads.ToArray())
        {
            var position = pair.Key;
            var pending = pair.Value;

            if (!_scheduler.IsCompleted(pending.Handle))
            {
                continue;
            }

            _pendingLoads.Remove(position);

            try
            {
                _scheduler.Wait(pending.Handle);

                // Мир мог быть уничтожен или запись чанка
                // могла быть удалена, пока шла загрузка.
                if (!_world.Chunks.TryGet(position, out var currentRecord) ||
                    !ReferenceEquals(currentRecord, pending.Record) ||
                    pending.Record.Lifecycle.Residency !=
                        ChunkResidencyState.Loading)
                {
                    pending.Result.Data?.Dispose();
                    pending.Result.Data = null;
                    continue;
                }

                if (pending.Result.Data is null)
                {
                    throw new InvalidOperationException(
                        $"Chunk loader returned no data for '{position}'.");
                }

                var chunk = new Chunk(
                    position,
                    pending.Result.Data);

                pending.Record.Attach(chunk);

                // Владение данными теперь принадлежит чанку.
                pending.Result.Data = null;

                pending.Record.Lifecycle.SetSimulation(
                    pending.Result.Simulation);

                pending.Record.Lifecycle.SetPresentation(
                    pending.Result.Presentation);
            }
            catch (Exception exception)
            {
                failure ??= exception;

                try
                {
                    if (pending.Record.Lifecycle.Residency ==
                        ChunkResidencyState.Loading)
                    {
                        pending.Record.Lifecycle.CancelLoading();
                    }

                    if (pending.RecordCreated &&
                        _world.Chunks.TryGet(position, out var currentRecord) &&
                        ReferenceEquals(currentRecord, pending.Record) &&
                        pending.Record.Lifecycle.Residency ==
                            ChunkResidencyState.Unloaded)
                    {
                        _world.Chunks.Remove(position);
                    }
                }
                catch (Exception cleanupException)
                {
                    failure ??= cleanupException;
                }
                finally
                {
                    pending.Result.Data?.Dispose();
                    pending.Result.Data = null;
                }
            }
        }
        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo
                .Capture(failure)
                .Throw();
        }
    }

    private void ApplyInterest(
    ChunkStreamingRequest request)
    {
        var presentation = new HashSet<ChunkPosition>(
            request.PresentationChunks);

        var simulation = _applySimulationPolicy
            ? new HashSet<ChunkPosition>(
                request.SimulationChunks)
            : null;

        foreach (var record in _world.Chunks.Records)
        {
            if (record.Chunk is null ||
                record.Lifecycle.Residency !=
                    ChunkResidencyState.Loaded)
            {
                continue;
            }

            var position = record.Lifecycle.Position;

            if (simulation is not null)
            {
                record.Lifecycle.SetSimulation(
                    simulation.Contains(position)
                        ? ChunkSimulationState.Simulating
                        : ChunkSimulationState.Suspended);
            }

            record.Lifecycle.SetPresentation(
                presentation.Contains(position)
                    ? ChunkPresentationState.Relevant
                    : ChunkPresentationState.Irrelevant);
        }
    }

    private sealed class PendingLoad
    {
        public PendingLoad(
            ChunkRecord record,
            bool recordCreated,
            ChunkLoadResult result,
            JobHandle handle)
        {
            Record =
                record;

            RecordCreated =
                recordCreated;

            Result =
                result;

            Handle =
                handle;
        }

        public ChunkRecord Record { get; }

        public bool RecordCreated { get; }

        public ChunkLoadResult Result { get; }

        public JobHandle Handle { get; }
    }
}