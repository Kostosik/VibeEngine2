using Engine.Core.Time;
using System.Text.Json;
using Engine.Core.Determinism;

namespace Engine.Core.Replays;

public static class ReplaySerializer
{
    private const int CurrentVersion = 2;

    private static readonly JsonSerializerOptions JsonOptions =
        new()
        {
            WriteIndented = true
        };

    public static void Save(
        Replay replay,
        string path,
        ReplayCommandRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(replay);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var file =
            new ReplayFile
            {
                Version =
                    CurrentVersion,
                SimulationVersion =
                    DeterministicSimulationVersion.Current,
                Frames =
                    replay.Frames
                        .Select(
                            frame =>
                                new ReplayFrameFile
                                {
                                    Tick =
                                        frame.Tick,

                                    Commands =
                                        frame.Commands
                                            .Select(
                                                registry.Serialize)
                                            .ToList()
                                })
                        .ToList()
            };

        var json =
            JsonSerializer.Serialize(
                file,
                JsonOptions);

        File.WriteAllText(
            path,
            json);
    }

    public static Replay Load(
        string path,
        ReplayCommandRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                "Replay file was not found.",
                path);
        }

        var json =
            File.ReadAllText(
                path);

        var file =
            JsonSerializer.Deserialize<ReplayFile>(
                json);

        if (file is null)
        {
            throw new InvalidDataException(
                "Replay file is empty or invalid.");
        }

        if (file.Version != CurrentVersion)
        {
            throw new InvalidDataException(
                $"Unsupported replay version '{file.Version}'.");
        }
        if (!DeterministicSimulationVersion.IsCompatible(
        file.SimulationVersion))
        {
            throw new InvalidDataException(
                $"Unsupported deterministic simulation version " +
                $"'{file.SimulationVersion}'. " +
                $"Expected '{DeterministicSimulationVersion.Current}'.");
        }
        if (file.Frames is null)
        {
            throw new InvalidDataException(
                "Replay frame collection is missing or invalid.");
        }

        var replay =
            new Replay();

            foreach (var frame in file.Frames)
            {
                if (frame is null)
                {
                    throw new InvalidDataException(
                        "Replay contains a null frame.");
                }

                if (frame.Commands is null)
                {
                    throw new InvalidDataException(
                        "Replay command collection is missing or invalid.");
                }

                foreach (var commandData in frame.Commands)
                {
                    replay
                        .GetOrCreateFrame(frame.Tick)
                        .Add(
                            registry.Deserialize(commandData));
                }
            
        }

        return replay;
    }

    private sealed class ReplayFile
    {
        public int Version { get; set; }

        public int SimulationVersion { get; set; }

        public List<ReplayFrameFile>? Frames { get; set; } = new();
    }

    private sealed class ReplayFrameFile
    {
        public Tick Tick { get; set; }

        public List<ReplayCommandData>? Commands { get; set; } = new();
    }
}