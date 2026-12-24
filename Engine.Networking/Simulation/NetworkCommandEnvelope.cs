using Engine.Core.Commands;
using Engine.Core.Time;

namespace Engine.Networking.Simulation;

public sealed record NetworkCommandEnvelope(
    ulong Sequence,
    Tick TargetTick,
    IReadOnlyList<ICommand> Commands);