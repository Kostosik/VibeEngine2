using Engine.Jobs.Scheduling;
using Engine.Navigation;
using Engine.Navigation.Chunks;
using Engine.Navigation.Maps;
using Engine.Navigation.Pathfinding;
using Engine.Navigation.Pathfinding.Algorithms;

namespace Engine.Tests.Navigation.Pathfinding;

public sealed class NavigationReliabilityTests
{
    private static NavigationPathQuery Query(int x, int y) => new(new(0, 0), new(x, y));
    private static NavigationQueryService Service(INavigationMap map) => new(map, new AStarPathfinder());

    [Fact]
    public void LargeCosts_AreFiniteAndPathCoordinatesCannotBeChanged()
    {
        var grid = new NavigationGrid(3, 1, float.MaxValue);
        var result = Service(grid).FindPath(Query(2, 0));
        Assert.True(result.Succeeded);
        Assert.Equal(2.0 * float.MaxValue, result.Path!.TotalCost);
        Assert.Throws<NotSupportedException>(() =>
            ((IList<NavigationCoordinate>)result.Path.Coordinates)[0] = new(1, 0));
    }

    [Fact]
    public void SmallIncrement_IsNotLostAtFloatPrecisionBoundary()
    {
        var grid = new NavigationGrid(3, 1);
        grid.SetTraversalCost(new(1, 0), 16_777_216f);
        var result = Service(grid).FindPath(Query(2, 0));
        Assert.Equal(16_777_217d, result.Path!.TotalCost);
    }

    [Fact]
    public void ExtremeCoordinates_DoNotWrap()
    {
        var map = new ChunkedNavigationMap(1, 1);
        map.AddChunk(new NavigationChunk(new(int.MaxValue, 0), 1, 1));
        map.AddChunk(new NavigationChunk(new(int.MinValue, 0), 1, 1));
        var result = Service(map).FindPath(new(new(int.MaxValue, 0), new(int.MinValue, 0)));
        Assert.Equal(NavigationQueryStatus.NoPath, result.Status);
    }

    [Fact]
    public void RepeatQuery_IsDeterministicAndUsesCorrectRevision()
    {
        var grid = new NavigationGrid(8, 8);
        var service = Service(grid);
        var first = service.FindPath(Query(7, 7));
        var next = service.FindPath(Query(7, 7));
        Assert.Equal(first.Path!.Coordinates.ToArray(), next.Path!.Coordinates.ToArray());
        Assert.True(first.IsCurrent(grid));
        Assert.False(first.IsCurrent(new NavigationGrid(8, 8)));
        grid.SetTraversalCost(new(1, 1), 1);
        Assert.True(first.IsCurrent(grid));
        grid.SetTraversalCost(new(1, 1), 2);
        Assert.False(first.IsCurrent(grid));
    }

    [Fact]
    public void RegisteredChunk_ControlsOwnershipAndVersion()
    {
        var chunk = new NavigationChunk(new(0, 0), 2, 2);
        var map = new ChunkedNavigationMap(2, 2);
        var other = new ChunkedNavigationMap(2, 2);
        chunk.Grid.SetTraversable(new(1, 1), false);
        map.AddChunk(chunk);
        var revision = map.Revision;
        Assert.Throws<InvalidOperationException>(() => other.AddChunk(chunk));
        Assert.Throws<InvalidOperationException>(() => chunk.Grid.SetTraversable(new(1, 1), true));
        Assert.Equal(revision, map.Revision);
        map.SetTraversable(new(1, 1), true);
        Assert.NotEqual(revision, map.Revision);
        Assert.True(map.RemoveChunk(new(0, 0)));
        chunk.Grid.SetTraversable(new(1, 1), false);
        other.AddChunk(chunk);
        Assert.False(other.IsTraversable(new(1, 1)));
    }

    [Fact]
    public void UnitCostFastPathFallsBackWhenChunkCostsChange()
    {
        var map = new ChunkedNavigationMap(3, 3);
        map.AddChunk(new NavigationChunk(new(0, 0), 3, 3));
        map.AddChunk(new NavigationChunk(new(1, 0), 3, 3));
        var pathfinder = new AStarPathfinder();
        var query = new NavigationPathQuery(new(0, 0), new(5, 0));
        Assert.Equal(5d, pathfinder.FindPath(map, query).Path!.TotalCost);

        for (var x = 0; x <= 5; x++)
            map.SetTraversalCost(new(x, 1), 0.1f);

        // Seven steps, six cheap entries and a final unit-cost entry.
        var weighted = pathfinder.FindPath(map, query);
        Assert.Equal(1d + 6d * 0.1f, weighted.Path!.TotalCost, 10);
        Assert.True(weighted.IsCurrent(map));

        for (var x = 0; x <= 5; x++)
            map.SetTraversalCost(new(x, 1), 1f);

        Assert.Equal(5d, pathfinder.FindPath(map, query).Path!.TotalCost);
    }

    [Fact]
    public async Task ReadScope_PreventsRemovalAndAllowsOtherReaders()
    {
        var map = new ChunkedNavigationMap(2, 2);
        map.AddChunk(new NavigationChunk(new(0, 0), 2, 2));
        using var ready = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var writerStarted = new ManualResetEventSlim();

        var reader = Task.Run(() =>
        {
            using var scope = map.AcquireRead();
            ready.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(5)));
            Assert.True(scope.IsTraversable(new(0, 0)));
            return scope.Revision;
        });

        Task<bool>? writer = null;
        try
        {
            Assert.True(ready.Wait(TimeSpan.FromSeconds(5)));
            var second = await Task.Run(() => Service(map).FindPath(Query(1, 1)));
            Assert.True(second.Succeeded);
            writer = Task.Run(() =>
            {
                writerStarted.Set();
                return map.RemoveChunk(new(0, 0));
            });
            Assert.True(writerStarted.Wait(TimeSpan.FromSeconds(5)));
            Assert.NotSame(writer, await Task.WhenAny(writer, Task.Delay(50)));
        }
        finally { release.Set(); }

        var revision = await reader;
        Assert.True(await writer!);
        Assert.NotEqual(revision, map.Revision);
        Assert.False(map.Contains(new(0, 0)));
    }

    [Fact]
    public void WorkBudgetAndCancellation_ReportSeparateStatuses()
    {
        var map = new NavigationGrid(16, 16);
        var service = Service(map);
        var limited = service.FindPath(Query(15, 15), new NavigationQueryOptions(3));
        Assert.Equal(NavigationQueryStatus.BudgetExceeded, limited.Status);
        Assert.Equal(3, limited.Statistics.Work);
        Assert.Null(limited.Path);
        Assert.True(limited.IsCurrent(map));

        using var source = new CancellationTokenSource();
        source.Cancel();
        var cancelled = service.FindPath(Query(15, 15), cancellationToken: source.Token);
        Assert.Equal(NavigationQueryStatus.Cancelled, cancelled.Status);
        Assert.Null(cancelled.Path);
        // A cancelled or limited query must not retain read locks.
        map.SetTraversable(new(3, 3), false);
    }

    [Fact]
    public void CancellationDuringSearch_ReleasesReadScope()
    {
        var grid = new NavigationGrid(4, 4);
        using var source = new CancellationTokenSource();
        var service = new NavigationQueryService(grid, new CancellingPathfinder(source));
        var result = service.FindPath(Query(3, 3), cancellationToken: source.Token);
        Assert.Equal(NavigationQueryStatus.Cancelled, result.Status);
        Assert.True(result.IsCurrent(grid));
        grid.SetTraversable(new(1, 1), false);
    }

    [Fact]
    public void Job_ReturnsStructuredBudgetFailureAndPropagatesUnexpectedErrors()
    {
        using var scheduler = new JobScheduler(1);
        var map = new NavigationGrid(8, 8);
        var service = Service(map);
        var handle = service.Schedule(scheduler, Query(7, 7), new NavigationQueryOptions(1),
            default, out var job);
        scheduler.Wait(handle);
        Assert.Equal(NavigationQueryStatus.BudgetExceeded, job.Result.Status);
        Assert.True(job.Result.IsCurrent(map));

        var failing = new NavigationQueryService(map, new ThrowingPathfinder());
        var failed = failing.Schedule(scheduler, Query(7, 7), out _);
        Assert.Throws<InvalidOperationException>(() => scheduler.Wait(failed));
        map.SetTraversable(new(1, 1), false);
    }

    [Fact]
    public void RegisteredChunk_UsesOnlyOwningMapReadScope()
    {
        var chunk = new NavigationChunk(new(0, 0), 2, 2);
        var map = new ChunkedNavigationMap(2, 2);
        map.AddChunk(chunk);
        Assert.Throws<InvalidOperationException>(() => chunk.Grid.AcquireRead());
        Assert.True(chunk.Grid.IsTraversable(new(0, 0)));

        // A failed registration must return ownership to the rejected grid.
        var duplicate = new NavigationChunk(new(0, 0), 2, 2);
        var revision = map.Revision;
        Assert.Throws<InvalidOperationException>(() => map.AddChunk(duplicate));
        Assert.Equal(revision, map.Revision);
        using (duplicate.Grid.AcquireRead()) { }

        Assert.True(map.RemoveChunk(new(0, 0)));
        using var scope = chunk.Grid.AcquireRead();
        Assert.True(scope.IsTraversable(new(0, 0)));
    }

    [Fact]
    public async Task Registration_WaitsForStandaloneScopeWithoutLockingMap()
    {
        var map = new ChunkedNavigationMap(2, 2);
        var chunk = new NavigationChunk(new(0, 0), 2, 2);
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var reader = Task.Run(() =>
        {
            using var scope = chunk.Grid.AcquireRead();
            held.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
        });
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writer = new Thread(() =>
        {
            try { map.AddChunk(chunk); completion.SetResult(); }
            catch (Exception exception) { completion.SetException(exception); }
        }) { IsBackground = true };
        try
        {
            Assert.True(held.Wait(TimeSpan.FromSeconds(5)));
            writer.Start();
            Assert.True(SpinWait.SpinUntil(() =>
                (writer.ThreadState & ThreadState.WaitSleepJoin) != 0, TimeSpan.FromSeconds(5)));
            var present = await Task.Run(() => map.Contains(new(0, 0)))
                .WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(present);
            Assert.False(completion.Task.IsCompleted);
        }
        finally { release.Set(); }
        await reader.WaitAsync(TimeSpan.FromSeconds(5));
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(map.Contains(new(0, 0)));
    }

    [Fact]
    public void ReadScope_AllowsCurrentRevisionAndPublicReads()
    {
        var chunked = new ChunkedNavigationMap(2, 2);
        chunked.AddChunk(new NavigationChunk(new(0, 0), 2, 2));
        foreach (var map in new IVersionedNavigationMap[] { new NavigationGrid(2, 2), chunked })
        {
            using var view = map.AcquireRead();
            var result = Service(view).FindPath(Query(1, 1));
            Assert.True(result.IsCurrent(map));
            Assert.Equal(view.Revision, map.Revision);
            Assert.True(map.Contains(new(0, 0)));
            Assert.True(map.IsTraversable(new(0, 0)));
            Assert.True(map.TryGetTraversalCost(new(0, 0), out var cost));
            Assert.Equal(1f, cost);
            Assert.Equal(1f, map.GetTraversalCost(new(0, 0)));
            if (map is ChunkedNavigationMap chunks)
                Assert.True(chunks.TryGetChunk(new(0, 0), out _));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MixedMagnitudeCosts_UseExactOrderingAndSharedBudget(bool largeFirst)
    {
        var grid = new NavigationGrid(3, 3);
        grid.SetTraversable(new(1, 1), false);
        grid.SetTraversalCost(new(0, largeFirst ? 0 : 1), float.MaxValue);
        grid.SetTraversalCost(new(2, largeFirst ? 0 : 1), float.MaxValue);
        grid.SetTraversalCost(new(0, largeFirst ? 1 : 0), 2f);
        var service = Service(grid);
        var query = new NavigationPathQuery(new(1, 0), new(1, 2));
        var result = service.FindPath(query);
        Assert.True(result.Succeeded);
        Assert.Equal(new NavigationCoordinate(2, 0), result.Path!.Coordinates[1]);
        Assert.Equal((double)float.MaxValue, result.Path.TotalCost);
        Assert.Equal(result.Path.Coordinates.ToArray(), service.FindPath(query).Path!.Coordinates.ToArray());

        var limited = service.FindPath(query, new NavigationQueryOptions(result.Statistics.Work - 1));
        Assert.Equal(NavigationQueryStatus.BudgetExceeded, limited.Status);
        Assert.Equal(result.Statistics.Work - 1, limited.Statistics.Work);
    }

    [Fact]
    public void ThrownCancellation_IsStructuredInSyncAndJobsButUnrelatedErrorsPropagate()
    {
        var map = new NavigationGrid(2, 2);
        using var sync = new CancellationTokenSource();
        var result = new NavigationQueryService(map, new TokenThrowingPathfinder(sync))
            .FindPath(Query(1, 1), cancellationToken: sync.Token);
        Assert.Equal(NavigationQueryStatus.Cancelled, result.Status);
        Assert.True(result.IsCurrent(map));

        using var scheduled = new CancellationTokenSource();
        using var scheduler = new JobScheduler(1);
        var service = new NavigationQueryService(map, new TokenThrowingPathfinder(scheduled));
        var handle = service.Schedule(scheduler, Query(1, 1), default, scheduled.Token, out var job);
        scheduler.Wait(handle);
        Assert.Equal(NavigationQueryStatus.Cancelled, job.Result.Status);
        Assert.True(job.Result.IsCurrent(map));

        using var unrelated = new CancellationTokenSource();
        var mismatch = new NavigationQueryService(map, new TokenThrowingPathfinder(unrelated));
        Assert.Throws<OperationCanceledException>(() => mismatch.FindPath(Query(1, 1)));
        map.SetTraversable(new(1, 1), false);
    }

    private sealed class TokenThrowingPathfinder(CancellationTokenSource source) : INavigationPathfinder
    {
        public NavigationQueryResult FindPath(INavigationMap map, NavigationPathQuery query,
            NavigationQueryOptions options = default, CancellationToken cancellationToken = default)
        {
            source.Cancel();
            source.Token.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Expected cancellation.");
        }
    }

    private sealed class CancellingPathfinder(CancellationTokenSource source) : INavigationPathfinder
    {
        public NavigationQueryResult FindPath(INavigationMap map, NavigationPathQuery query,
            NavigationQueryOptions options = default, CancellationToken cancellationToken = default) =>
            new AStarPathfinder().FindPath(new CancellingMap(map, source), query, options, cancellationToken);
    }

    private sealed class CancellingMap(INavigationMap map, CancellationTokenSource source) : INavigationMap
    {
        public bool Contains(NavigationCoordinate coordinate) => map.Contains(coordinate);
        public bool IsTraversable(NavigationCoordinate coordinate) => map.IsTraversable(coordinate);
        public float GetTraversalCost(NavigationCoordinate coordinate)
        {
            source.Cancel();
            return map.GetTraversalCost(coordinate);
        }
    }

    private sealed class ThrowingPathfinder : INavigationPathfinder
    {
        public NavigationQueryResult FindPath(INavigationMap map, NavigationPathQuery query,
            NavigationQueryOptions options = default, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Expected test error");
    }
}
