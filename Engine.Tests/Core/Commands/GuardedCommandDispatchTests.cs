using Engine.Core.Commands;

namespace Engine.Tests.Core.Commands;

public sealed class GuardedCommandDispatchTests
{
    [Fact]
    public void DispatchPending_RejectsGuardedCommandAndContinues()
    {
        var queue = new CommandQueue();

        using var dispatcher = new CommandDispatcher(queue);

        var handler = new TestHandler();

        using var subscription = dispatcher.Register(handler);

        var dispatched = 0;

        dispatcher.CommandDispatched += _ => dispatched++;

        queue.Enqueue(new TestCommand(10), _ => false);
        queue.Enqueue(new TestCommand(20), _ => true);
        queue.Enqueue(new TestCommand(30));

        dispatcher.DispatchPending();

        Assert.Equal(50, handler.Value);
        Assert.Equal(2, dispatched);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void DispatchPending_EvaluatesGuardAgainstCurrentState()
    {
        var queue = new CommandQueue();

        using var dispatcher = new CommandDispatcher(queue);

        var handler = new TestHandler();

        using var subscription = dispatcher.Register(handler);

        queue.Enqueue(new TestCommand(1));

        queue.Enqueue(
            new TestCommand(100),
            _ => handler.Value == 0);

        dispatcher.DispatchPending();

        Assert.Equal(1, handler.Value);
        Assert.Equal(0, queue.Count);
    }

    [Fact]
    public void DispatchPending_RejectedCommandsConsumeBudget()
    {
        var queue = new CommandQueue();

        using var dispatcher = new CommandDispatcher(
            queue,
            maxCommandsPerDispatch: 2);

        var handler = new TestHandler();

        using var subscription = dispatcher.Register(handler);

        queue.Enqueue(new TestCommand(1), _ => false);
        queue.Enqueue(new TestCommand(2), _ => false);
        queue.Enqueue(new TestCommand(3));

        Assert.Throws<InvalidOperationException>(
            dispatcher.DispatchPending);

        Assert.Equal(0, handler.Value);
        Assert.Equal(1, queue.Count);

        dispatcher.DispatchPending();

        Assert.Equal(3, handler.Value);
        Assert.Equal(0, queue.Count);
    }

    private sealed record TestCommand(int Value) : ICommand;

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