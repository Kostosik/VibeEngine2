namespace Engine.Core.Commands;

public sealed class CommandQueue
{
    internal readonly record struct Entry(
        ICommand Command,
        Func<ICommand, bool>? Guard,
        ICommandGuardStorage? GuardStorage = null,
        int GuardIndex = 0)
    {
        public bool HasGuard =>
            Guard is not null ||
            GuardStorage is not null;

        public bool EvaluateGuard()
        {
            if (GuardStorage is not null)
            {
                return GuardStorage.Evaluate(
                    GuardIndex,
                    Command);
            }

            return Guard?.Invoke(Command) ?? true;
        }

        public void ReleaseGuard()
        {
            GuardStorage?.Release(GuardIndex);
        }
    }

    private readonly Queue<Entry> _commands = new();

    public int Count =>
        _commands.Count;

    public void Enqueue(ICommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        _commands.Enqueue(
            new Entry(command, null));
    }

    public void Enqueue(
        ICommand command,
        Func<ICommand, bool> guard)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(guard);

        _commands.Enqueue(
            new Entry(command, guard));
    }

    public void Enqueue<TState>(
        ICommand command,
        CommandGuard<TState> guard,
        in TState state)
        where TState : struct
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(guard);

        var index = guard.Rent(in state);

        try
        {
            _commands.Enqueue(
                new Entry(
                    command,
                    null,
                    guard,
                    index));
        }
        catch
        {
            ((ICommandGuardStorage)guard).Release(index);

            throw;
        }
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
            entry.ReleaseGuard();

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
        while (_commands.TryDequeue(out var entry))
        {
            entry.ReleaseGuard();
        }
    }
}