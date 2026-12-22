using Engine.Core.Commands;
using Engine.Core.Determinism;
using Engine.Core.Events;
using Engine.Core.Replays;
using Engine.Core.Systems;
using Engine.Core.Time;
using Engine.Simulations;

namespace Engine.Tests.Replays;

public sealed class ReplayTests
{
    [Fact]
    public void ReplaySerializer_LoadRejectsLegacyFormat()
    {
        var path = Path.GetTempFileName();

        try
        {
            File.WriteAllText(
                path,
                """
            {
                "Version": 1,
                "Frames": []
            }
            """);

            var exception = Assert.Throws<InvalidDataException>(
                () => ReplaySerializer.Load(
                    path,
                    new ReplayCommandRegistry()));

            Assert.Contains(
                "Unsupported replay version",
                exception.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReplaySerializer_LoadRejectsNullFrame()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            $"vibeengine-replay-{Guid.NewGuid():N}.json");

        File.WriteAllText(
            path,
            $$"""
            {
                "Version": 2,
                "SimulationVersion": {{DeterministicSimulationVersion.Current}},
                "Frames": [null]
            }
            """);

        try
        {
            Assert.Throws<InvalidDataException>(
                () => ReplaySerializer.Load(
                    path,
                    new ReplayCommandRegistry()));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void ReplaySerializer_LoadRejectsNullCommandCollection()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            $"vibeengine-replay-{Guid.NewGuid():N}.json");

        File.WriteAllText(
            path,
            $$"""
            {
                "Version": 2,
                "SimulationVersion": {{DeterministicSimulationVersion.Current}},
                "Frames": [{"Commands": null}]
            }
            """);

        try
        {
            Assert.Throws<InvalidDataException>(
                () => ReplaySerializer.Load(
                    path,
                    new ReplayCommandRegistry()));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void Replay_MergesCommandsForSameTick()
    {
        var replay =
            new Replay();

        var first =
            replay.GetOrCreateFrame(
                new Tick(1));

        first.Add(
            new TestReplayCommand(
                1));

        replay.GetOrCreateFrame(
                new Tick(2))
            .Add(
                new TestReplayCommand(
                    2));

        replay.GetOrCreateFrame(
                new Tick(1))
            .Add(
                new TestReplayCommand(
                    3));

        Assert.Equal(
            2,
            replay.Frames.Count);

        Assert.Equal(
            2,
            replay.Frames[0].Commands.Count);
    }

    [Fact]
    public void ReplaySerializer_LoadRejectsNullFrameCollection()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            $"vibeengine-replay-{Guid.NewGuid():N}.json");

        File.WriteAllText(
            path,
            $$"""
            {
                "Version": 2,
                "SimulationVersion": {{DeterministicSimulationVersion.Current}},
                "Frames": null
            }
            """);

        try
        {
            Assert.Throws<InvalidDataException>(
                () => ReplaySerializer.Load(
                    path,
                    new ReplayCommandRegistry()));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void ReplaySerializer_LoadRejectsIncompatibleSimulationVersion(
    int version)
    {
        var path = Path.GetTempFileName();

        try
        {
            File.WriteAllText(
                path,
                $$"""
            {
                "Version": 2,
                "SimulationVersion": {{version}},
                "Frames": []
            }
            """);

            var exception = Assert.Throws<InvalidDataException>(
                () => ReplaySerializer.Load(
                    path,
                    new ReplayCommandRegistry()));

            Assert.Contains(
                "Unsupported deterministic simulation version",
                exception.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReplaySerializer_LoadRejectsMissingSimulationVersion()
    {
        var path = Path.GetTempFileName();

        try
        {
            File.WriteAllText(
                path,
                """
            {
                "Version": 2,
                "Frames": []
            }
            """);

            var exception = Assert.Throws<InvalidDataException>(
                () => ReplaySerializer.Load(
                    path,
                    new ReplayCommandRegistry()));

            Assert.Contains(
                "Unsupported deterministic simulation version",
                exception.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private sealed class TestReplayCommand :
    ICommand
    {
        public TestReplayCommand(
            int value)
        {
            Value = value;
        }

        public int Value { get; }
    }

    [Fact]
    public void Replay_TryGetFrameReturnsExistingFrame()
    {
        var replay = new Replay();

        var expected = replay.GetOrCreateFrame(
            new Tick(100));

        Assert.True(
            replay.TryGetFrame(new Tick(100), out var actual));

        Assert.Same(expected, actual);

        Assert.False(
            replay.TryGetFrame(new Tick(101), out var missing));

        Assert.Null(missing);
    }

    [Fact]
    public void Replay_CollectionsRejectExternalMutation()
    {
        var replay = new Replay();

        var frame = replay.GetOrCreateFrame(new Tick(1));

        frame.Add(new TestReplayCommand(10));

        var frames = Assert.IsAssignableFrom<IList<ReplayFrame>>(
            replay.Frames);

        var commands = Assert.IsAssignableFrom<IList<ICommand>>(
            frame.Commands);

        Assert.Throws<NotSupportedException>(
            () => frames.Clear());

        Assert.Throws<NotSupportedException>(
            () => commands.Clear());

        Assert.Single(replay.Frames);
        Assert.Single(frame.Commands);
    }

    [Fact]
    public void ReplayPlayer_MissingTickDoesNotEnqueueCommands()
    {
        var replay = new Replay();

        replay.GetOrCreateFrame(new Tick(100))
            .Add(new TestReplayCommand(10));

        var player = new ReplayPlayer(replay);
        var queue = new CommandQueue();

        player.EnqueueCommands(new Tick(99), queue);

        Assert.Equal(0, queue.Count);

        player.EnqueueCommands(new Tick(100), queue);

        Assert.Equal(1, queue.Count);
    }

    [Fact]
    public void Replay_ProducesSameStateAfterSaveAndLoad()
    {
        const int tickCount = 10;

        var replay =
            new Replay();

        var worldA =
            new ReplayTestState();

        var worldB =
            new ReplayTestState();

        var simulationA =
            CreateSimulation(
                worldA);

        var simulationB =
            CreateSimulation(
                worldB);

        simulationA.RegisterDeterministicState(
            worldA);

        simulationB.RegisterDeterministicState(
            worldB);

        simulationA.Initialize();
        simulationB.Initialize();

        var replayPath =
            Path.Combine(
                Path.GetTempPath(),
                $"vibeengine-replay-{Guid.NewGuid():N}.json");

        try
        {
            using var recorder =
                new ReplayRecorder(
                    replay,
                    simulationA.CommandDispatcher);

            recorder.Start(
                Tick.Zero);

            var tick =
                Tick.Zero;

            for (var i = 0; i < tickCount; i++)
            {
                tick++;

                recorder.SetTick(
                    tick);

                simulationA.Commands.Enqueue(
                    new AddValueCommand(1));

                simulationA.FixedUpdate(
                    new FixedSystemContext(
                        new SimulationTime(
                            default,
                            tick)));
            }

            recorder.Stop();

            var registry =
                new ReplayCommandRegistry();

            registry.Register<AddValueCommand>(
                "add_value");

            ReplaySerializer.Save(
                replay,
                replayPath,
                registry);

            var loadedReplay =
                ReplaySerializer.Load(
                    replayPath,
                    registry);

            var player =
                new ReplayPlayer(
                    loadedReplay);

            tick =
                Tick.Zero;

            for (var i = 0; i < tickCount; i++)
            {
                tick++;

                player.EnqueueCommands(
                    tick,
                    simulationB.Commands);

                simulationB.FixedUpdate(
                    new FixedSystemContext(
                        new SimulationTime(
                            default,
                            tick)));
            }

            var hashA =
                simulationA.GetStateHash();

            var hashB =
                simulationB.GetStateHash();

            Assert.Equal(
                tickCount,
                worldA.Value);

            Assert.Equal(
                tickCount,
                worldB.Value);

            Assert.Equal(
                hashA,
                hashB);

            Assert.Equal(
                tickCount,
                replay.Frames.Count);

            Assert.Equal(
                replay.Frames.Count,
                loadedReplay.Frames.Count);

            simulationA.Shutdown();
            simulationB.Shutdown();
        }
        finally
        {
            if (File.Exists(replayPath))
            {
                File.Delete(replayPath);
            }
        }
    }

    private static Simulation CreateSimulation(
        ReplayTestState state)
    {
        var scheduler =
            new SystemScheduler();

        var commands =
            new CommandQueue();

        var events =
            new EventBus();

        var handler =
            new AddValueCommandHandler(
                state);

        var simulation =
            new Simulation(
                scheduler,
                commands,
                events);

        simulation.CommandDispatcher.Register(
            handler);

        return simulation;
    }

    private sealed class AddValueCommand
        : ICommand
    {
        public AddValueCommand(
            int value)
        {
            Value = value;
        }

        public int Value { get; }
    }

    private sealed class AddValueCommandHandler
        : ICommandHandler<AddValueCommand>
    {
        private readonly ReplayTestState _state;

        public AddValueCommandHandler(
            ReplayTestState state)
        {
            _state = state;
        }

        public void Handle(
            AddValueCommand command)
        {
            _state.Value += command.Value;
        }
    }

    private sealed class ReplayTestState
        : IDeterministicState
    {
        public int Value { get; set; }

        public void AddToHash(
            ref DeterministicStateHasher hasher)
        {
            hasher.AddInt32(
                Value);
        }
    }
}