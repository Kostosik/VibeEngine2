namespace Engine.Core.Commands;

public sealed class CommandDispatcher : IDisposable
{
    private bool _disposed;
    private bool _isDispatching;

    public const int DefaultMaxCommandsPerDispatch = 100_000;

    public int MaxCommandsPerDispatch { get; }
    public event Action<ICommand>? CommandDispatched;

    private readonly CommandQueue _queue;

    private readonly Dictionary<
        Type,
        Action<ICommand>> _handlers = new();

    public CommandDispatcher(CommandQueue queue)
        : this(queue, DefaultMaxCommandsPerDispatch)
    {
    }

    public CommandDispatcher(
        CommandQueue queue,
        int maxCommandsPerDispatch)
    {
        ArgumentNullException.ThrowIfNull(queue);

        if (maxCommandsPerDispatch <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxCommandsPerDispatch));
        }

        _queue = queue;
        MaxCommandsPerDispatch = maxCommandsPerDispatch;
    }

    public int PendingCount =>
        _queue.Count;

    public CommandHandlerSubscription Register<TCommand>(
        ICommandHandler<TCommand> handler)
        where TCommand : ICommand
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(
            handler);

        var commandType =
            typeof(TCommand);
        if (commandType.IsInterface || commandType.IsAbstract)
        {
            throw new ArgumentException(
                $"Command handlers require a concrete command type. " +
                $"'{commandType.Name}' is not concrete.");
        }
        if (_handlers.ContainsKey(
                commandType))
        {
            throw new InvalidOperationException(
                $"A handler for command " +
                $"'{commandType.Name}' is already registered.");
        }

        Action<ICommand> wrapper =
            command =>
                handler.Handle(
                    (TCommand)command);

        _handlers.Add(
            commandType,
            wrapper);

        return new CommandHandlerSubscription(
            () =>
                Unregister(
                    commandType,
                    wrapper));
    }

    public void DispatchPending()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_isDispatching)
        {
            throw new InvalidOperationException(
                "Command dispatcher does not support reentrant dispatch.");
        }

        _isDispatching = true;

        var processedCount = 0;

        try
        {
            while (_queue.TryPeekEntry(out var entry))
            {
                if (processedCount >= MaxCommandsPerDispatch)
                {
                    throw new InvalidOperationException(
                        $"Command dispatch limit of " +
                        $"{MaxCommandsPerDispatch} commands exceeded. " +
                        $"Pending commands: {_queue.Count}.");
                }

                var command = entry.Command;

                if (entry.HasGuard)
                {
                    _queue.TryDequeueEntry(out _);

                    processedCount++;

                    bool authorized;

                    try
                    {
                        authorized = entry.EvaluateGuard();
                    }
                    finally
                    {
                        entry.ReleaseGuard();
                    }

                    if (!authorized)
                    {
                        continue;
                    }
                }

                var commandType = command.GetType();

                if (!_handlers.TryGetValue(
                        commandType,
                        out var handler))
                {
                    throw new InvalidOperationException(
                        $"No handler is registered for command " +
                        $"'{commandType.Name}'.");
                }

                if (!entry.HasGuard)
                {
                    _queue.TryDequeueEntry(out _);

                    processedCount++;
                }

                handler(command);

                CommandDispatched?.Invoke(command);
            }
        }
        finally
        {
            _isDispatching = false;
        }
    }

    public void ClearPending()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _queue.Clear();
    }

    private void Unregister(
        Type commandType,
        Action<ICommand> handler)
    {
        if (!_handlers.TryGetValue(
                commandType,
                out var registeredHandler))
        {
            return;
        }

        if (!ReferenceEquals(
                registeredHandler,
                handler))
        {
            return;
        }

        _handlers.Remove(
            commandType);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_isDispatching)
        {
            throw new InvalidOperationException(
                "Command dispatcher cannot be disposed during dispatch.");
        }

        _handlers.Clear();
        CommandDispatched = null;
        _disposed = true;
    }
}