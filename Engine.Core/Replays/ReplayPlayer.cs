using Engine.Core.Commands;
using Engine.Core.Time;

namespace Engine.Core.Replays;

public sealed class ReplayPlayer
{
    private readonly Replay _replay;

    public ReplayPlayer(
        Replay replay)
    {
        ArgumentNullException.ThrowIfNull(replay);

        _replay = replay;
    }

    public void EnqueueCommands(
    Tick tick,
    CommandQueue queue)
    {
        ArgumentNullException.ThrowIfNull(queue);

        if (!_replay.TryGetFrame(tick, out var frame))
        {
            return;
        }

        var commands = frame.Commands;

        for (var i = 0; i < commands.Count; i++)
        {
            queue.Enqueue(commands[i]);
        }
    }
}