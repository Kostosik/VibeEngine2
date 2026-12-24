using Engine.Core.Commands;

namespace Engine.Tests.Core.Commands;

public sealed class StatefulCommandGuardTests
{
    [Fact]
    public void Dispatch_UsesIndependentGuardStates()
    {
        var queue = new CommandQueue();

        using var dispatcher =
            new CommandDispatcher(queue);

        var handler = new TestHandler();

        using var registration =
            dispatcher.Register(handler);

        var guard = new CommandGuard<GuardState>(
            static (in GuardState state, ICommand command) =>
                state.Allowed);

        queue.Enqueue(
            new TestCommand(10),
            guard,
            new GuardState(true));

        queue.Enqueue(
            new TestCommand(100),
            guard,
            new GuardState(false));

        queue.Enqueue(
            new TestCommand(20),
            guard,
            new GuardState(true));

        dispatcher.DispatchPending();

        Assert.Equal(30, handler.Value);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void ClearAndDequeue_AllowGuardReuse()
    {
        var queue = new CommandQueue();

        using var dispatcher =
            new CommandDispatcher(queue);

        var handler = new TestHandler();

        using var registration =
            dispatcher.Register(handler);

        var guard = new CommandGuard<GuardState>(
            static (in GuardState state, ICommand command) =>
                state.Allowed);

        queue.Enqueue(
            new TestCommand(100),
            guard,
            new GuardState(false));

        Assert.True(queue.TryDequeue(out _));

        queue.Enqueue(
            new TestCommand(200),
            guard,
            new GuardState(false));

        queue.Clear();

        queue.Enqueue(
            new TestCommand(5),
            guard,
            new GuardState(true));

        dispatcher.DispatchPending();

        Assert.Equal(5, handler.Value);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void Dispatch_WhenGuardThrows_AllowsReuse()
    {
        var queue = new CommandQueue();

        using var dispatcher =
            new CommandDispatcher(queue);

        var handler = new TestHandler();

        using var registration =
            dispatcher.Register(handler);

        var shouldThrow = true;

        var guard = new CommandGuard<GuardState>(
            (in GuardState state, ICommand command) =>
            {
                if (shouldThrow)
                {
                    throw new InvalidOperationException();
                }

                return state.Allowed;
            });

        queue.Enqueue(
            new TestCommand(100),
            guard,
            new GuardState(true));

        Assert.Throws<InvalidOperationException>(
            dispatcher.DispatchPending);

        Assert.Equal(0, queue.Count);
        Assert.Equal(0, handler.Value);

        shouldThrow = false;

        queue.Enqueue(
            new TestCommand(7),
            guard,
            new GuardState(true));

        dispatcher.DispatchPending();

        Assert.Equal(7, handler.Value);
        Assert.Equal(0, queue.Count);
    }

    private readonly record struct GuardState(
        bool Allowed);

    private sealed record TestCommand(int Value) :
        ICommand;

    private sealed class TestHandler :
        ICommandHandler<TestCommand>
    {
        public int Value { get; private set; }

        public void Handle(TestCommand command)
        {
            Value += command.Value;
        }
    }
}