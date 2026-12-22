using Engine.Core.Commands;
using Engine.Core.Time;
using System.Collections.ObjectModel;

namespace Engine.Core.Replays;

public sealed class ReplayFrame
{
    private readonly List<ICommand> _commands = new();

    private readonly ReadOnlyCollection<ICommand> _commandsView;

    internal ReplayFrame(
        Tick tick)
    {
        Tick = tick;
        _commandsView = _commands.AsReadOnly();
    }

    public Tick Tick { get; }

    public IReadOnlyList<ICommand> Commands =>
        _commandsView;

    public void Add(
        ICommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        _commands.Add(command);
    }
}