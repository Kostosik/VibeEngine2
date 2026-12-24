namespace Engine.Core.Commands;

public sealed class CommandQueue
{
    internal readonly record struct Entry(
        ICommand Command,
        Func<ICommand, bool>? Guard);

    private readonly Queue<Entry> _commands = new();

    public int Count =>
        _commands.Count;

    public void Enqueue(ICommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        _commands.Enqueue(new Entry(command, null));
    }

    public void Enqueue(
        ICommand command,
        Func<ICommand, bool> guard)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(guard);

        _commands.Enqueue(new Entry(command, guard));
    }

    public bool TryPeek(out ICommand? command)
    {
        if (_commands.TryPeek(out var entry))
        {
            command = entry.Command;
            return true;
        }

        command = null;
        return false;
    }

    public bool TryDequeue(out ICommand? command)
    {
        if (_commands.TryDequeue(out var entry))
        {
            command = entry.Command;
            return true;
        }

        command = null;
        return false;
    }

    internal bool TryPeekEntry(out Entry entry)
    {
        return _commands.TryPeek(out entry);
    }

    internal bool TryDequeueEntry(out Entry entry)
    {
        return _commands.TryDequeue(out entry);
    }

    public void Clear()
    {
        _commands.Clear();
    }
}