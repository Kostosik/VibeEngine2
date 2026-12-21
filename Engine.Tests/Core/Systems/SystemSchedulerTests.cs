using Engine.Core.Math;
using Engine.Core.Systems;
using Engine.Core.Time;

namespace Engine.Tests.Systems;

public sealed class SystemSchedulerTests
{
    [Fact]
    public void RegistrationCannotBeModifiedAfterBuild()
    {
        var scheduler =
            new SystemScheduler();

        var registration =
            scheduler.Add(
                new LockTestSystemA(),
                SystemPhase.Update);

        scheduler.Add(
            new LockTestSystemB(),
            SystemPhase.Update);

        scheduler.Build();

        Assert.Throws<InvalidOperationException>(
            () =>
                registration.After<LockTestSystemB>());

        Assert.Throws<InvalidOperationException>(
            () =>
                registration.Before<LockTestSystemB>());
    }

    private sealed class LockTestSystemA :
    IUpdateSystem
    {
        public void Update(
            SystemContext context)
        {
        }
    }

    private sealed class LockTestSystemB :
        IUpdateSystem
    {
        public void Update(
            SystemContext context)
        {
        }
    }

    [Fact]
    public void SystemsExecuteAccordingToDependencies()
    {
        var execution = new List<string>();

        var scheduler = new SystemScheduler();

        scheduler.Add(
            new StatisticsSystem(execution),
            SystemPhase.FixedUpdate)
            .After<ProductionSystem>()
            .After<LogisticsSystem>();

        scheduler.Add(
            new ProductionSystem(execution),
            SystemPhase.FixedUpdate)
            .After<BuildingSystem>();

        scheduler.Add(
            new LogisticsSystem(execution),
            SystemPhase.FixedUpdate)
            .After<BuildingSystem>();

        scheduler.Add(
            new BuildingSystem(execution),
            SystemPhase.FixedUpdate);

        scheduler.Build();

        scheduler.FixedUpdate(
            new FixedSystemContext(
                new SimulationTime(
                    Fixed32.FromRatio(1, 20),
                    new Tick(1))));

        Assert.Equal(
            new[]
            {
                "Building",
                "Production",
                "Logistics",
                "Statistics"
            },
            execution);
    }

    [Fact]
    public void IndependentSystemsUseRegistrationOrder()
    {
        var execution = new List<string>();

        var scheduler = new SystemScheduler();

        scheduler.Add(
            new LogisticsSystem(execution),
            SystemPhase.FixedUpdate);

        scheduler.Add(
            new ProductionSystem(execution),
            SystemPhase.FixedUpdate);

        scheduler.Build();

        scheduler.FixedUpdate(
            new FixedSystemContext(
                new SimulationTime(
                    Fixed32.FromRatio(1, 20),
                    new Tick(1))));

        Assert.Equal(
            new[]
            {
                "Logistics",
                "Production"
            },
            execution);
    }

    [Fact]
    public void BeforeCreatesDependency()
    {
        var execution = new List<string>();

        var scheduler = new SystemScheduler();

        scheduler.Add(
            new StatisticsSystem(execution),
            SystemPhase.FixedUpdate);

        scheduler.Add(
            new BuildingSystem(execution),
            SystemPhase.FixedUpdate)
            .Before<StatisticsSystem>();

        scheduler.Build();

        scheduler.FixedUpdate(
            new FixedSystemContext(
                new SimulationTime(
                    Fixed32.FromRatio(1, 20),
                    new Tick(1))));

        Assert.Equal(
            new[]
            {
                "Building",
                "Statistics"
            },
            execution);
    }

    [Fact]
    public void UpdateAndFixedUpdateHaveSeparatePlans()
    {
        var execution = new List<string>();

        var scheduler = new SystemScheduler();

        scheduler.Add(
            new InputSystem(execution),
            SystemPhase.Update);

        scheduler.Add(
            new BuildingSystem(execution),
            SystemPhase.FixedUpdate);

        scheduler.Build();

        scheduler.Update(
            new SystemContext(
                new TimeSnapshot(
                    Duration.FromMilliseconds(16),
                    Duration.FromMilliseconds(16),
                    new Tick(0))));

        Assert.Equal(
            new[]
            {
                "Input"
            },
            execution);

        scheduler.FixedUpdate(
            new FixedSystemContext(
                new SimulationTime(
                    Fixed32.FromRatio(1, 20),
                    new Tick(1))));

        Assert.Equal(
            new[]
            {
                "Input",
                "Building"
            },
            execution);
    }

    [Fact]
    public void MissingDependencyThrows()
    {
        var execution = new List<string>();

        var scheduler = new SystemScheduler();

        scheduler.Add(
            new ProductionSystem(execution),
            SystemPhase.FixedUpdate)
            .After<BuildingSystem>();

        Assert.Throws<InvalidOperationException>(
            () => scheduler.Build());
    }

    [Fact]
    public void CrossPhaseDependencyThrows()
    {
        var execution = new List<string>();

        var scheduler = new SystemScheduler();

        scheduler.Add(
            new InputSystem(execution),
            SystemPhase.Update);

        scheduler.Add(
            new ProductionSystem(execution),
            SystemPhase.FixedUpdate)
            .After<InputSystem>();

        Assert.Throws<InvalidOperationException>(
            () => scheduler.Build());
    }

    [Fact]
    public void CyclicDependencyThrows()
    {
        var execution = new List<string>();

        var scheduler = new SystemScheduler();

        scheduler.Add(
            new BuildingSystem(execution),
            SystemPhase.FixedUpdate)
            .After<StatisticsSystem>();

        scheduler.Add(
            new StatisticsSystem(execution),
            SystemPhase.FixedUpdate)
            .After<BuildingSystem>();

        Assert.Throws<InvalidOperationException>(
            () => scheduler.Build());
    }

    [Fact]
    public void DuplicateSystemTypeThrows()
    {
        var execution = new List<string>();

        var scheduler = new SystemScheduler();

        scheduler.Add(
            new BuildingSystem(execution),
            SystemPhase.FixedUpdate);

        Assert.Throws<InvalidOperationException>(
            () =>
                scheduler.Add(
                    new BuildingSystem(execution),
                    SystemPhase.FixedUpdate));
    }

    [Fact]
    public void ExecuteBeforeBuildThrows()
    {
        var scheduler = new SystemScheduler();

        scheduler.Add(
            new BuildingSystem(new List<string>()),
            SystemPhase.FixedUpdate);

        Assert.Throws<InvalidOperationException>(
            () =>
                scheduler.FixedUpdate(
                    new FixedSystemContext(
                        new SimulationTime(
                            Fixed32.FromRatio(1, 20),
                            new Tick(1)))));
    }

    [Fact]
    public void AddAfterBuildThrows()
    {
        var scheduler = new SystemScheduler();

        scheduler.Add(
            new BuildingSystem(new List<string>()),
            SystemPhase.FixedUpdate);

        scheduler.Build();

        Assert.Throws<InvalidOperationException>(
            () =>
                scheduler.Add(
                    new ProductionSystem(new List<string>()),
                    SystemPhase.FixedUpdate));
    }

    [Fact]
    public async Task ConcurrentExecutionIsRejected()
    {
        using var scheduler = new SystemScheduler();

        scheduler.Add(
            new ExecutionGuardUpdateSystem(),
            SystemPhase.Update);

        scheduler.Build();

        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        scheduler.SystemExecuting += _ =>
        {
            entered.Set();

            if (!release.Wait(TimeSpan.FromSeconds(10)))
            {
                throw new TimeoutException();
            }
        };

        var execution = Task.Run(
            () => scheduler.Update(default!));

        try
        {
            Assert.True(
                entered.Wait(TimeSpan.FromSeconds(5)));

            Assert.Throws<InvalidOperationException>(
                () => scheduler.Update(default!));
        }
        finally
        {
            release.Set();

            await execution;
        }
    }

    [Fact]
    public void ExecutionGuardIsReleasedAfterException()
    {
        using var scheduler = new SystemScheduler();

        scheduler.Add(
            new ExecutionGuardUpdateSystem(),
            SystemPhase.Update);

        scheduler.Build();

        var expectedException =
            new InvalidOperationException("Execution failed.");

        Action<SystemRegistration> observer =
            _ => throw expectedException;

        scheduler.SystemExecuting += observer;

        var actualException =
            Assert.Throws<InvalidOperationException>(
                () => scheduler.Update(default!));

        Assert.Same(
            expectedException,
            actualException);

        scheduler.SystemExecuting -= observer;

        var executedCount = 0;

        scheduler.SystemExecuted +=
            _ => executedCount++;

        scheduler.Update(default!);

        Assert.Equal(1, executedCount);
    }

    [Fact]
    public async Task ConcurrentDisposeIsRejected()
    {
        using var scheduler = new SystemScheduler();

        scheduler.Add(
            new ExecutionGuardUpdateSystem(),
            SystemPhase.Update);

        scheduler.Build();

        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        scheduler.SystemExecuting += _ =>
        {
            entered.Set();

            if (!release.Wait(TimeSpan.FromSeconds(10)))
            {
                throw new TimeoutException();
            }
        };

        var execution = Task.Run(
            () => scheduler.Update(default!));

        try
        {
            Assert.True(
                entered.Wait(TimeSpan.FromSeconds(5)));

            Assert.Throws<InvalidOperationException>(
                () => scheduler.Dispose());
        }
        finally
        {
            release.Set();
            await execution;
        }

        Assert.True(scheduler.IsBuilt);

        scheduler.Dispose();

        Assert.False(scheduler.IsBuilt);
    }

    [Fact]
    public void DisposeLocksUnbuiltRegistrations()
    {
        using var scheduler = new SystemScheduler();

        var registration = scheduler.Add(
            new ExecutionGuardUpdateSystem(),
            SystemPhase.Update);

        scheduler.Dispose();

        Assert.Throws<InvalidOperationException>(
            () => registration
                .Before<ExecutionGuardFixedSystem>());

        Assert.Throws<InvalidOperationException>(
            () => registration
                .After<ExecutionGuardFixedSystem>());
    }

    [Fact]
    public void DisposedSchedulerRejectsOperations()
    {
        using var scheduler = new SystemScheduler();

        scheduler.Add(
            new ExecutionGuardUpdateSystem(),
            SystemPhase.Update);

        scheduler.Build();
        scheduler.Dispose();

        Assert.False(scheduler.IsBuilt);
        Assert.Equal(0, scheduler.SystemCount);

        Assert.Throws<ObjectDisposedException>(
            () => scheduler.Add(
                new ExecutionGuardUpdateSystem(),
                SystemPhase.Update));

        Assert.Throws<ObjectDisposedException>(
            () => scheduler.Build());

        Assert.Throws<ObjectDisposedException>(
            () => scheduler.Update(default!));

        Assert.Throws<ObjectDisposedException>(
            () => scheduler.FixedUpdate(default!));

        scheduler.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisposeDuringExecutionIsRejected(
    bool fixedPhase)
    {
        using var scheduler = new SystemScheduler();

        var system = new ExceptionProbeSystem();

        scheduler.Add(
            system,
            fixedPhase
                ? SystemPhase.FixedUpdate
                : SystemPhase.Update);

        scheduler.Build();

        scheduler.SystemExecuting += _ =>
        {
            Assert.Throws<InvalidOperationException>(
                () => scheduler.Dispose());
        };

        if (fixedPhase)
            scheduler.FixedUpdate(default!);
        else
            scheduler.Update(default!);

        Assert.Equal(1, system.ExecutionCount);
        Assert.True(scheduler.IsBuilt);
        Assert.Equal(1, scheduler.SystemCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExecutedObserverExceptionIsPropagated(
    bool fixedPhase)
    {
        using var scheduler = new SystemScheduler();

        var system = new ExceptionProbeSystem();

        scheduler.Add(
            system,
            fixedPhase
                ? SystemPhase.FixedUpdate
                : SystemPhase.Update);

        scheduler.Build();

        var expectedException =
            new InvalidOperationException("Observer failed.");

        scheduler.SystemExecuted +=
            _ => throw expectedException;

        var actualException =
            Assert.Throws<InvalidOperationException>(
                () =>
                {
                    if (fixedPhase)
                        scheduler.FixedUpdate(default!);
                    else
                        scheduler.Update(default!);
                });

        Assert.Same(expectedException, actualException);
        Assert.Equal(1, system.ExecutionCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExecutingObserverFailurePreventsSystemExecution(
    bool fixedPhase)
    {
        using var scheduler = new SystemScheduler();

        var system = new ExceptionProbeSystem();

        scheduler.Add(
            system,
            fixedPhase
                ? SystemPhase.FixedUpdate
                : SystemPhase.Update);

        scheduler.Build();

        var expectedException =
            new InvalidOperationException("Observer failed.");

        scheduler.SystemExecuting +=
            _ => throw expectedException;

        var notificationCount = 0;

        scheduler.SystemExecuted +=
            _ => notificationCount++;

        var actualException =
            Assert.Throws<InvalidOperationException>(
                () =>
                {
                    if (fixedPhase)
                        scheduler.FixedUpdate(default!);
                    else
                        scheduler.Update(default!);
                });

        Assert.Same(expectedException, actualException);
        Assert.Equal(0, system.ExecutionCount);
        Assert.Equal(0, notificationCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SystemExceptionTakesPrecedenceOverObserverException(
    bool fixedPhase)
    {
        using var scheduler = new SystemScheduler();

        var expectedException =
            new InvalidOperationException("System failed.");

        var system = new ExceptionProbeSystem
        {
            Failure = expectedException
        };

        scheduler.Add(
            system,
            fixedPhase
                ? SystemPhase.FixedUpdate
                : SystemPhase.Update);

        scheduler.Build();

        var notificationCount = 0;

        scheduler.SystemExecuted += _ =>
        {
            notificationCount++;

            throw new InvalidOperationException(
                "Observer failed.");
        };

        var actualException =
            Assert.Throws<InvalidOperationException>(
                () =>
                {
                    if (fixedPhase)
                        scheduler.FixedUpdate(default!);
                    else
                        scheduler.Update(default!);
                });

        Assert.Same(expectedException, actualException);
        Assert.Equal(1, system.ExecutionCount);
        Assert.Equal(1, notificationCount);
    }

    [Fact]
    public void RedundantDependenciesPreserveExecutionOrder()
    {
        using var scheduler = new SystemScheduler();

        scheduler.Add(
            new GraphSystemC(),
            SystemPhase.Update)
            .After<GraphSystemB>()
            .After<GraphSystemA>();

        scheduler.Add(
            new GraphSystemB(),
            SystemPhase.Update)
            .After<GraphSystemA>();

        scheduler.Add(
            new GraphSystemA(),
            SystemPhase.Update)
            .Before<GraphSystemB>()
            .Before<GraphSystemB>();

        scheduler.Build();

        var executed = new List<Type>();

        scheduler.SystemExecuting +=
            item => executed.Add(item.SystemType);

        scheduler.Update(default!);

        Assert.Equal(
            new[]
            {
            typeof(GraphSystemA),
            typeof(GraphSystemB),
            typeof(GraphSystemC)
            },
            executed);
    }

    [Fact]
    public void FailedBuildAllowsConfigurationAndRetry()
    {
        using var scheduler = new SystemScheduler();

        var registration = scheduler.Add(
            new GraphSystemA(),
            SystemPhase.Update)
            .After<GraphSystemB>();

        Assert.Throws<InvalidOperationException>(
            () => scheduler.Build());

        Assert.False(scheduler.IsBuilt);

        scheduler.Add(
            new GraphSystemB(),
            SystemPhase.Update);

        scheduler.Add(
            new GraphSystemC(),
            SystemPhase.Update);

        registration.Before<GraphSystemC>();

        scheduler.Build();

        var executed = new List<Type>();

        scheduler.SystemExecuting +=
            item => executed.Add(item.SystemType);

        scheduler.Update(default!);

        Assert.True(scheduler.IsBuilt);

        Assert.Equal(
            new[]
            {
            typeof(GraphSystemB),
            typeof(GraphSystemA),
            typeof(GraphSystemC)
            },
            executed);
    }

    [Fact]
    public void CycleDiagnosticIdentifiesCycleParticipants()
    {
        using var scheduler = new SystemScheduler();

        scheduler.Add(
            new GraphSystemC(),
            SystemPhase.Update)
            .After<GraphSystemA>();

        scheduler.Add(
            new GraphSystemA(),
            SystemPhase.Update)
            .After<GraphSystemB>();

        scheduler.Add(
            new GraphSystemB(),
            SystemPhase.Update)
            .After<GraphSystemA>();

        var exception =
            Assert.Throws<InvalidOperationException>(
                () => scheduler.Build());

        Assert.Contains(
            nameof(GraphSystemA),
            exception.Message);

        Assert.Contains(
            nameof(GraphSystemB),
            exception.Message);

        Assert.DoesNotContain(
            nameof(GraphSystemC),
            exception.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SelfDependencyIsRejected(bool before)
    {
        using var scheduler = new SystemScheduler();

        var registration = scheduler.Add(
            new GraphSystemA(),
            SystemPhase.Update);

        if (before)
            registration.Before<GraphSystemA>();
        else
            registration.After<GraphSystemA>();

        var exception =
            Assert.Throws<InvalidOperationException>(
                () => scheduler.Build());

        Assert.Contains(
            "cannot depend on itself",
            exception.Message);

        Assert.False(scheduler.IsBuilt);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ReentrantExecutionIsRejected(
    bool outerFixed,
    bool innerFixed)
    {
        using var scheduler = new SystemScheduler();

        scheduler.Add(
            new ExecutionGuardUpdateSystem(),
            SystemPhase.Update);

        scheduler.Add(
            new ExecutionGuardFixedSystem(),
            SystemPhase.FixedUpdate);

        scheduler.Build();

        var rejectedCount = 0;

        scheduler.SystemExecuting += _ =>
        {
            Assert.Throws<InvalidOperationException>(
                () =>
                {
                    if (innerFixed)
                        scheduler.FixedUpdate(default!);
                    else
                        scheduler.Update(default!);
                });

            rejectedCount++;
        };

        if (outerFixed)
            scheduler.FixedUpdate(default!);
        else
            scheduler.Update(default!);

        Assert.Equal(1, rejectedCount);
    }

    [Fact]
    public void ExecutionStatisticsAreReplacedAfterEachPass()
    {
        using var scheduler = new SystemScheduler();

        var system = new ExceptionProbeSystem();

        scheduler.Add(
            system,
            SystemPhase.Update);

        scheduler.Build();

        system.Failure =
            new InvalidOperationException();

        Assert.Throws<InvalidOperationException>(
            () => scheduler.Update(default!));

        system.Failure = null;

        scheduler.Update(default!);

        Assert.Equal(
            new SystemExecutionStatistics(
                SystemPhase.Update,
                1, 1, 1, true),
            scheduler.LastUpdateStatistics!.Value);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 1, 0)]
    [InlineData(2, 1, 1)]
    public void ExecutionStatisticsReportFailure(
    int failureStage,
    int expectedStarted,
    int expectedCompleted)
    {
        using var scheduler = new SystemScheduler();

        var system = new ExceptionProbeSystem();

        var failure =
            new InvalidOperationException("Execution failed.");

        scheduler.Add(
            system,
            SystemPhase.Update);

        scheduler.Build();

        switch (failureStage)
        {
            case 0:
                scheduler.SystemExecuting +=
                    _ => throw failure;
                break;

            case 1:
                system.Failure = failure;
                break;

            case 2:
                scheduler.SystemExecuted +=
                    _ => throw failure;
                break;
        }

        var actual =
            Assert.Throws<InvalidOperationException>(
                () => scheduler.Update(default!));

        Assert.Same(failure, actual);

        Assert.Equal(
            new SystemExecutionStatistics(
                SystemPhase.Update,
                1,
                expectedStarted,
                expectedCompleted,
                false),
            scheduler.LastUpdateStatistics!.Value);
    }

    [Fact]
    public void ExecutionStatisticsAreTrackedPerPhase()
    {
        using var scheduler = new SystemScheduler();

        scheduler.Add(
            new ExecutionGuardUpdateSystem(),
            SystemPhase.Update);

        scheduler.Add(
            new ExecutionGuardFixedSystem(),
            SystemPhase.FixedUpdate);

        scheduler.Build();

        Assert.Null(scheduler.LastUpdateStatistics);
        Assert.Null(scheduler.LastFixedUpdateStatistics);

        scheduler.Update(default!);

        Assert.Equal(
            new SystemExecutionStatistics(
                SystemPhase.Update,
                1, 1, 1, true),
            scheduler.LastUpdateStatistics!.Value);

        Assert.Null(scheduler.LastFixedUpdateStatistics);

        scheduler.FixedUpdate(default!);

        Assert.Equal(
            new SystemExecutionStatistics(
                SystemPhase.FixedUpdate,
                1, 1, 1, true),
            scheduler.LastFixedUpdateStatistics!.Value);

        Assert.Equal(
            new SystemExecutionStatistics(
                SystemPhase.Update,
                1, 1, 1, true),
            scheduler.LastUpdateStatistics!.Value);
    }

    [Fact]
    public void SequentialExecutionDoesNotAllocate()
    {
        using var scheduler = new SystemScheduler();

        var system = new ExceptionProbeSystem();

        scheduler.Add(
            system,
            SystemPhase.Update);

        scheduler.Build();

        for (var i = 0; i < 1000; i++)
        {
            scheduler.Update(default!);
        }

        var before =
            GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < 1000; i++)
        {
            scheduler.Update(default!);
        }

        var allocated =
            GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(2000, system.ExecutionCount);
        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void ExecutionStrategyCannotModifyPlan()
    {
        using var scheduler =
            new SystemScheduler(
                new PlanMutationProbeStrategy());

        var system = new ExceptionProbeSystem();

        scheduler.Add(
            system,
            SystemPhase.Update);

        scheduler.Build();

        scheduler.Update(default!);
        scheduler.Update(default!);

        Assert.Equal(2, system.ExecutionCount);
    }

    private sealed class PlanMutationProbeStrategy
    : ISystemExecutionStrategy
    {
        public void Execute<TSystem>(
            IReadOnlyList<IReadOnlyList<TSystem>> batches,
            Action<TSystem> execute)
            where TSystem : class
        {
            var mutablePlan =
                Assert.IsAssignableFrom<
                    IList<IReadOnlyList<TSystem>>>(
                        batches);

            Assert.True(mutablePlan.IsReadOnly);

            Assert.Throws<NotSupportedException>(
                () => mutablePlan.Clear());

            foreach (var batch in batches)
            {
                var mutableBatch =
                    Assert.IsAssignableFrom<IList<TSystem>>(
                        batch);

                Assert.True(mutableBatch.IsReadOnly);

                Assert.Throws<NotSupportedException>(
                    () => mutableBatch.Clear());

                foreach (var system in batch)
                {
                    execute(system);
                }
            }
        }
    }

    private sealed class ExecutionGuardUpdateSystem
    : IUpdateSystem
    {
        public void Update(SystemContext context)
        {
        }
    }

    private sealed class ExecutionGuardFixedSystem
        : IFixedUpdateSystem
    {
        public void FixedUpdate(FixedSystemContext context)
        {
        }
    }

    private sealed class ExceptionProbeSystem
    : IUpdateSystem, IFixedUpdateSystem
    {
        public Exception? Failure { get; set; }

        public int ExecutionCount { get; private set; }

        public void Update(SystemContext context)
        {
            Execute();
        }

        public void FixedUpdate(FixedSystemContext context)
        {
            Execute();
        }

        private void Execute()
        {
            ExecutionCount++;

            if (Failure is not null)
            {
                throw Failure;
            }
        }
    }

    private sealed class GraphSystemA : IUpdateSystem
    {
        public void Update(SystemContext context)
        {
        }
    }

    private sealed class GraphSystemB : IUpdateSystem
    {
        public void Update(SystemContext context)
        {
        }
    }

    private sealed class GraphSystemC : IUpdateSystem
    {
        public void Update(SystemContext context)
        {
        }
    }
}