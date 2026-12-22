using Engine.Core.Time;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Engine.Core.Replays;

public sealed class Replay
{
    private readonly List<ReplayFrame> _frames = new();

    private readonly Dictionary<
        Tick,
        ReplayFrame> _framesByTick =
        new();

    private readonly ReadOnlyCollection<ReplayFrame> _framesView;

    public Replay()
    {
        _framesView = _frames.AsReadOnly();
    }

    public IReadOnlyList<ReplayFrame> Frames =>
        _framesView;

    public bool TryGetFrame(
        Tick tick,
        [NotNullWhen(true)] out ReplayFrame? frame)
    {
        return _framesByTick.TryGetValue(
            tick,
            out frame);
    }

    public ReplayFrame GetOrCreateFrame(
        Tick tick)
    {
        if (_framesByTick.TryGetValue(
                tick,
                out var existing))
        {
            return existing;
        }

        var frame =
            new ReplayFrame(
                tick);

        _frames.Add(
            frame);

        _framesByTick.Add(
            tick,
            frame);

        return frame;
    }
}