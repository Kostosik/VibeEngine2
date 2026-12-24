namespace Engine.Core.Commands;

public delegate bool CommandGuardPredicate<TState>(
    in TState state,
    ICommand command)
    where TState : struct;

internal interface ICommandGuardStorage
{
    bool Evaluate(int index, ICommand command);

    void Release(int index);
}

/// <summary>
/// Reusable storage for stateful command guards.
/// All operations must run on the owning application thread.
/// </summary>
public sealed class CommandGuard<TState> :
    ICommandGuardStorage
    where TState : struct
{
    private readonly CommandGuardPredicate<TState> _predicate;

    private readonly List<TState> _states = new();

    private readonly Stack<int> _freeIndices = new();

    public CommandGuard(
        CommandGuardPredicate<TState> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);

        _predicate = predicate;
    }

    internal int Rent(in TState state)
    {
        if (_freeIndices.TryPop(out var index))
        {
            _states[index] = state;

            return index;
        }

        index = _states.Count;

        _states.Add(state);

        return index;
    }

    bool ICommandGuardStorage.Evaluate(
        int index,
        ICommand command)
    {
        var state = _states[index];

        return _predicate(in state, command);
    }

    void ICommandGuardStorage.Release(int index)
    {
        _states[index] = default;

        _freeIndices.Push(index);
    }
}