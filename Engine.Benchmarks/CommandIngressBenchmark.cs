using System.Diagnostics;
using Engine.Core.Commands;
using Engine.Core.Time;
using Engine.ECS;
using Engine.Networking.GameSessions.Commands;
using Engine.Networking.GameSessions.Integration;
using Engine.Networking.GameSessions.Participants;
using Engine.Networking.GameSessions.Sessions;
using Engine.Networking.Protocol;
using Engine.Networking.Sessions;
using Engine.Networking.Simulation;
using Engine.Networking.Transport;

namespace Engine.Benchmarks;

internal static class CommandIngressBenchmark
{
    private const int WarmupTicks = 500;
    private const int MeasurementTicks = 2000;

    private static readonly NetworkProtocolIdentity Identity =
        new(
            1,
            new Guid("56c8a6d7-3929-4f44-babd-972854c613bc"),
            1);

    public static void Run()
    {
        Console.WriteLine("Command Ingress Benchmark");
        Console.WriteLine($"Runtime: {Environment.Version}");
        Console.WriteLine($"CPU: {Environment.ProcessorCount}");
        Console.WriteLine();

        Measure(0, 0);
        Measure(100, 1);
        Measure(100, 4);
        Measure(500, 2);

        Console.WriteLine("Plain Command Dispatch");
        Console.WriteLine();

        MeasurePlainDispatch(100);
        MeasurePlainDispatch(1000);
        MeasurePlainDispatch(10000);
    }
    private static void MeasurePlainDispatch(
    int commandsPerTick)
    {
        var queue = new CommandQueue();

        using var dispatcher =
            new CommandDispatcher(queue);

        var handler = new BenchmarkHandler();

        using var registration =
            dispatcher.Register(handler);

        var command = new BenchmarkCommand();

        void ProcessTick()
        {
            for (var i = 0; i < commandsPerTick; i++)
            {
                queue.Enqueue(command);
            }

            dispatcher.DispatchPending();
        }

        for (var i = 0; i < WarmupTicks; i++)
        {
            ProcessTick();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var initialCount = handler.Count;

        var allocatedBefore =
            GC.GetAllocatedBytesForCurrentThread();

        var started = Stopwatch.GetTimestamp();

        for (var i = 0; i < MeasurementTicks; i++)
        {
            ProcessTick();
        }

        var elapsed =
            Stopwatch.GetElapsedTime(started);

        var allocated =
            GC.GetAllocatedBytesForCurrentThread() -
            allocatedBefore;

        var expectedCommands =
            (long)commandsPerTick * MeasurementTicks;

        if (handler.Count - initialCount != expectedCommands ||
            queue.Count != 0)
        {
            throw new InvalidOperationException(
                "Unexpected command dispatch result.");
        }

        var nsPerTick =
            elapsed.TotalNanoseconds / MeasurementTicks;

        var bytesPerTick =
            (double)allocated / MeasurementTicks;

        Console.WriteLine(
            $"Plain Dispatch: {commandsPerTick} commands/tick");

        Console.WriteLine(
            $"  Time/tick: {nsPerTick:N1} ns");

        Console.WriteLine(
            $"  Alloc/tick: {bytesPerTick:N1} B");

        Console.WriteLine(
            $"  Time/command: " +
            $"{nsPerTick / commandsPerTick:N1} ns");

        Console.WriteLine();
    }
    private static void Measure(
        int participantCount,
        int commandsPerParticipant)
    {
        using var world = new World();

        using var game = new GameSession(world);

        using var network = new NetworkSession(
            new LoopbackTransport(),
            new NetworkProtocolOptions(
                NetworkProtocolRole.Server,
                Identity));

        using var membership = new PeerMembershipAdapter(
            network,
            game,
            _ => true);

        var queue = new CommandQueue();

        using var dispatcher =
            new CommandDispatcher(queue);

        var handler = new BenchmarkHandler();

        using var registration =
            dispatcher.Register(handler);

        using var ingress = new ServerCommandIngress(
            game,
            membership,
            queue,
            Authorize,
            new Tick(1));

        var participants =
            new ParticipantId[participantCount];

        for (var i = 0; i < participants.Length; i++)
        {
            participants[i] =
                game.AddLocalParticipant().Id;
        }

        var commands =
            new ICommand[commandsPerParticipant];

        for (var i = 0; i < commands.Length; i++)
        {
            commands[i] = new BenchmarkCommand();
        }

        ulong sequence = 0;

        void ProcessTick()
        {
            var tick = ingress.NextTick;

            sequence++;

            var envelope = new NetworkCommandEnvelope(
                sequence,
                tick,
                commands);

            foreach (var participant in participants)
            {
                var result = ingress.SubmitLocal(
                    participant,
                    envelope);

                if (result != CommandSubmissionResult.Accepted)
                {
                    throw new InvalidOperationException(
                        $"Command rejected: {result}");
                }
            }

            ingress.ProcessTick(tick);

            dispatcher.DispatchPending();
        }

        for (var i = 0; i < WarmupTicks; i++)
        {
            ProcessTick();
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var initialCount = handler.Count;

        var allocatedBefore =
            GC.GetAllocatedBytesForCurrentThread();

        var started = Stopwatch.GetTimestamp();

        for (var i = 0; i < MeasurementTicks; i++)
        {
            ProcessTick();
        }

        var elapsed =
            Stopwatch.GetElapsedTime(started);

        var allocated =
            GC.GetAllocatedBytesForCurrentThread() -
            allocatedBefore;

        var commandsPerTick =
            participantCount * commandsPerParticipant;

        var expectedCommands =
            (long)commandsPerTick * MeasurementTicks;

        if (handler.Count - initialCount != expectedCommands)
        {
            throw new InvalidOperationException(
                "Unexpected executed command count.");
        }

        if (ingress.PendingCommandCount != 0 ||
            queue.Count != 0)
        {
            throw new InvalidOperationException(
                "Commands remained after measurement.");
        }

        var nsPerTick =
            elapsed.TotalNanoseconds / MeasurementTicks;

        var bytesPerTick =
            (double)allocated / MeasurementTicks;

        Console.WriteLine(
            $"Participants: {participantCount}, " +
            $"Commands/tick: {commandsPerTick}");

        Console.WriteLine(
            $"  Time/tick: {nsPerTick:N1} ns");

        Console.WriteLine(
            $"  Alloc/tick: {bytesPerTick:N1} B");

        if (commandsPerTick > 0)
        {
            Console.WriteLine(
                $"  Time/command: " +
                $"{nsPerTick / commandsPerTick:N1} ns");

            Console.WriteLine(
                $"  Alloc/command: " +
                $"{bytesPerTick / commandsPerTick:N1} B");
        }

        Console.WriteLine();
    }

    private static bool Authorize(
        in CommandContext context,
        ICommand command)
    {
        return command is BenchmarkCommand;
    }

    private sealed class BenchmarkCommand : ICommand
    {
    }

    private sealed class BenchmarkHandler :
        ICommandHandler<BenchmarkCommand>
    {
        public long Count { get; private set; }

        public void Handle(BenchmarkCommand command)
        {
            Count++;
        }
    }
}