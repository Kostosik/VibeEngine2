using Engine.Core.Time;
using Engine.Physics;
using Engine.Worlds.Spatial;
using Engine.Core.Application;
using Engine.Core.Events;

namespace Engine.Runtime;

public sealed class EngineRuntimeOptions
{
    public EngineRuntimeOptions()
    {
        ChunkSize =
            new ChunkSize(
                32,
                32);

        SimulationRate =
            new SimulationRate(
                20);

        Physics =
            new PhysicsSettings2D();

        ToolingEnabled =
            true;
    }

    public ChunkSize ChunkSize { get; init; }
    public GameLoopOptions GameLoop { get; init; } = new();
    public int MaxEventsPerDispatch { get; init; } =
    EventBus.DefaultMaxEventsPerDispatch;

    public SimulationRate SimulationRate { get; init; }

    public PhysicsSettings2D Physics { get; init; }

    public bool ToolingEnabled { get; init; }
}