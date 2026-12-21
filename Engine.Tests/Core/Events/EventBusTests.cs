using Engine.Core.Events;

namespace Engine.Tests.Events;

public sealed class EventBusTests
{
    [Fact]
    public void ReentrantDispatchIsRejected()
    {
        using var eventBus = new EventBus();

        eventBus.Subscribe<TestEvent>(
            _ => eventBus.DispatchPending());

        eventBus.Publish(new TestEvent(1));

        var exception = Assert.Throws<InvalidOperationException>(
            () => eventBus.DispatchPending());

        Assert.Equal(
            "Event bus does not support reentrant dispatch.",
            exception.Message);
    }

    [Fact]
    public void ReentrantDispatchDoesNotChangeDeliveryOrder()
    {
        using var eventBus = new EventBus();

        var received = new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event =>
            {
                received.Add(@event.Value * 10 + 1);

                Assert.Throws<InvalidOperationException>(
                    () => eventBus.DispatchPending());
            });

        eventBus.Subscribe<TestEvent>(
            @event =>
            {
                received.Add(@event.Value * 10 + 2);
            });

        eventBus.Publish(new TestEvent(1));
        eventBus.Publish(new TestEvent(2));

        eventBus.DispatchPending();

        Assert.Equal(
            new[] { 11, 12, 21, 22 },
            received);

        Assert.Equal(0, eventBus.PendingCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidDispatchLimitIsRejected(int limit)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new EventBus(limit));
    }

    [Fact]
    public void DisposedEventBusRejectsOperations()
    {
        var eventBus = new EventBus();

        var subscription = eventBus.Subscribe<TestEvent>(
            _ => { });

        eventBus.Publish(new TestEvent(1));

        eventBus.Dispose();

        Assert.Equal(0, eventBus.PendingCount);

        Assert.Throws<ObjectDisposedException>(
            () => eventBus.HasSubscribers<TestEvent>());

        Assert.Throws<ObjectDisposedException>(
            () => eventBus.Publish(new TestEvent(2)));

        Assert.Throws<ObjectDisposedException>(
            () => eventBus.Subscribe<TestEvent>(_ => { }));

        Assert.Throws<ObjectDisposedException>(
            () => eventBus.DispatchPending());

        Assert.Throws<ObjectDisposedException>(
            () => eventBus.ClearPending());

        Assert.Throws<ObjectDisposedException>(
            () => eventBus.ClearSubscriptions());

        subscription.Dispose();
        eventBus.Dispose();
    }

    [Fact]
    public void ClearPendingPreservesCurrentDelivery()
    {
        using var eventBus = new EventBus();

        var received = new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event =>
            {
                received.Add(@event.Value * 10 + 1);

                eventBus.ClearPending();
            });

        eventBus.Subscribe<TestEvent>(
            @event => received.Add(@event.Value * 10 + 2));

        eventBus.Publish(new TestEvent(1));
        eventBus.Publish(new TestEvent(2));

        eventBus.DispatchPending();

        Assert.Equal(new[] { 11, 12 }, received);
        Assert.Equal(0, eventBus.PendingCount);
    }

    [Fact]
    public void ClearSubscriptionsPreservesCurrentDelivery()
    {
        using var eventBus = new EventBus();

        var received = new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event =>
            {
                received.Add(@event.Value * 10 + 1);

                eventBus.ClearSubscriptions();
            });

        eventBus.Subscribe<TestEvent>(
            @event => received.Add(@event.Value * 10 + 2));

        eventBus.Publish(new TestEvent(1));
        eventBus.Publish(new TestEvent(2));

        eventBus.DispatchPending();

        Assert.Equal(new[] { 11, 12 }, received);
        Assert.False(eventBus.HasSubscribers<TestEvent>());
        Assert.Equal(0, eventBus.PendingCount);
    }

    [Fact]
    public void SubscriptionChangesApplyToSubsequentEvents()
    {
        using var eventBus = new EventBus();

        var received = new List<int>();

        EventSubscription? secondSubscription = null;

        eventBus.Subscribe<TestEvent>(
            @event =>
            {
                received.Add(@event.Value * 10 + 1);

                if (@event.Value == 1)
                {
                    secondSubscription!.Dispose();

                    eventBus.Subscribe<TestEvent>(
                        next => received.Add(
                            next.Value * 10 + 3));
                }
            });

        secondSubscription = eventBus.Subscribe<TestEvent>(
            @event => received.Add(@event.Value * 10 + 2));

        eventBus.Publish(new TestEvent(1));
        eventBus.Publish(new TestEvent(2));

        eventBus.DispatchPending();

        Assert.Equal(
            new[] { 11, 12, 21, 23 },
            received);
    }

    [Fact]
    public void DisposeDuringDispatchIsRejected()
    {
        using var eventBus = new EventBus();

        var received = new List<int>();

        eventBus.Subscribe<TestEvent>(
            _ =>
            {
                Assert.Throws<InvalidOperationException>(
                    () => eventBus.Dispose());
            });

        eventBus.Subscribe<TestEvent>(
            @event => received.Add(@event.Value));

        eventBus.Publish(new TestEvent(1));
        eventBus.Publish(new TestEvent(2));

        eventBus.DispatchPending();

        Assert.Equal(new[] { 1, 2 }, received);
        Assert.Equal(0, eventBus.PendingCount);
    }

    [Fact]
    public void EventsPublishedBeforeHandlerFailureRemainPending()
    {
        using var eventBus = new EventBus();

        var subscription = eventBus.Subscribe<TestEvent>(
            @event =>
            {
                eventBus.Publish(new TestEvent(3));

                throw new InvalidOperationException(
                    "Handler failed.");
            });

        eventBus.Publish(new TestEvent(1));
        eventBus.Publish(new TestEvent(2));

        Assert.Throws<InvalidOperationException>(
            () => eventBus.DispatchPending());

        Assert.Equal(2, eventBus.PendingCount);

        subscription.Dispose();

        var received = new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event => received.Add(@event.Value));

        eventBus.DispatchPending();

        Assert.Equal(new[] { 2, 3 }, received);
        Assert.Equal(0, eventBus.PendingCount);
    }

    [Fact]
    public void HandlerExceptionStopsCurrentEventDelivery()
    {
        using var eventBus = new EventBus();

        var received = new List<int>();

        var expectedException =
            new InvalidOperationException("Handler failed.");

        eventBus.Subscribe<TestEvent>(
            _ => received.Add(1));

        eventBus.Subscribe<TestEvent>(
            _ =>
            {
                received.Add(2);
                throw expectedException;
            });

        eventBus.Subscribe<TestEvent>(
            _ => received.Add(3));

        eventBus.Publish(new TestEvent(10));

        var actualException =
            Assert.Throws<InvalidOperationException>(
                () => eventBus.DispatchPending());

        Assert.Same(expectedException, actualException);
        Assert.Equal(new[] { 1, 2 }, received);
        Assert.Equal(0, eventBus.PendingCount);
    }

    [Fact]
    public void DispatchLimitPreservesPendingEventOrder()
    {
        using var eventBus = new EventBus(2);

        var received = new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event => received.Add(@event.Value));

        for (var i = 1; i <= 4; i++)
        {
            eventBus.Publish(new TestEvent(i));
        }

        Assert.Throws<InvalidOperationException>(
            () => eventBus.DispatchPending());

        Assert.Equal(new[] { 1, 2 }, received);
        Assert.Equal(2, eventBus.PendingCount);

        eventBus.DispatchPending();

        Assert.Equal(new[] { 1, 2, 3, 4 }, received);
        Assert.Equal(0, eventBus.PendingCount);
    }

    [Fact]
    public void DispatchCompletesWhenEventCountEqualsLimit()
    {
        using var eventBus = new EventBus(3);

        var received = new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event => received.Add(@event.Value));

        eventBus.Publish(new TestEvent(1));
        eventBus.Publish(new TestEvent(2));
        eventBus.Publish(new TestEvent(3));

        eventBus.DispatchPending();

        Assert.Equal(new[] { 1, 2, 3 }, received);
        Assert.Equal(0, eventBus.PendingCount);
    }

    [Fact]
    public void DispatchLimitStopsInfiniteEventCascade()
    {
        using var eventBus = new EventBus(3);

        var received = new List<int>();

        var subscription = eventBus.Subscribe<TestEvent>(
            @event =>
            {
                received.Add(@event.Value);

                eventBus.Publish(
                    new TestEvent(@event.Value + 1));
            });

        eventBus.Publish(new TestEvent(1));

        Assert.Throws<InvalidOperationException>(
            () => eventBus.DispatchPending());

        Assert.Equal(new[] { 1, 2, 3 }, received);
        Assert.Equal(1, eventBus.PendingCount);

        subscription.Dispose();

        eventBus.Subscribe<TestEvent>(
            @event => received.Add(@event.Value));

        eventBus.DispatchPending();

        Assert.Equal(new[] { 1, 2, 3, 4 }, received);
        Assert.Equal(0, eventBus.PendingCount);
    }

    [Fact]
    public void DispatchGuardIsReleasedAfterException()
    {
        using var eventBus = new EventBus();

        var expectedException =
            new InvalidOperationException("Handler failed.");

        var subscription = eventBus.Subscribe<TestEvent>(
            _ => throw expectedException);

        eventBus.Publish(new TestEvent(1));
        eventBus.Publish(new TestEvent(2));

        var actualException = Assert.Throws<InvalidOperationException>(
            () => eventBus.DispatchPending());

        Assert.Same(expectedException, actualException);
        Assert.Equal(1, eventBus.PendingCount);

        subscription.Dispose();

        var received = new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event => received.Add(@event.Value));

        eventBus.DispatchPending();

        Assert.Equal(new[] { 2 }, received);
        Assert.Equal(0, eventBus.PendingCount);
    }

    [Fact]
    public void PublishAddsPendingEvent()
    {
        var eventBus =
            new EventBus();

        eventBus.Publish(
            new TestEvent(42));

        Assert.Equal(
            1,
            eventBus.PendingCount);
    }

    [Fact]
    public void PublishRejectsNullEvent()
    {
        var eventBus = new EventBus();

        Assert.Throws<ArgumentNullException>(
            () => eventBus.Publish<TestEvent>(null!));

        Assert.Equal(0, eventBus.PendingCount);
    }

    [Fact]
    public void PublishDoesNotInvokeHandlerImmediately()
    {
        var eventBus =
            new EventBus();

        var received =
            new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event =>
                received.Add(
                    @event.Value));

        eventBus.Publish(
            new TestEvent(42));

        Assert.Empty(
            received);
    }

    [Fact]
    public void DispatchPendingInvokesHandler()
    {
        var eventBus =
            new EventBus();

        var received =
            new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event =>
                received.Add(
                    @event.Value));

        eventBus.Publish(
            new TestEvent(42));

        eventBus.DispatchPending();

        Assert.Equal(
            new[]
            {
                42
            },
            received);

        Assert.Equal(
            0,
            eventBus.PendingCount);
    }

    [Fact]
    public void MultipleHandlersReceiveEvent()
    {
        var eventBus =
            new EventBus();

        var first =
            new List<int>();

        var second =
            new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event =>
                first.Add(
                    @event.Value));

        eventBus.Subscribe<TestEvent>(
            @event =>
                second.Add(
                    @event.Value));

        eventBus.Publish(
            new TestEvent(10));

        eventBus.DispatchPending();

        Assert.Equal(
            new[]
            {
                10
            },
            first);

        Assert.Equal(
            new[]
            {
                10
            },
            second);
    }

    [Fact]
    public void EventsAreDispatchedInPublishOrder()
    {
        var eventBus =
            new EventBus();

        var received =
            new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event =>
                received.Add(
                    @event.Value));

        eventBus.Publish(
            new TestEvent(1));

        eventBus.Publish(
            new TestEvent(2));

        eventBus.Publish(
            new TestEvent(3));

        eventBus.DispatchPending();

        Assert.Equal(
            new[]
            {
                1,
                2,
                3
            },
            received);
    }

    [Fact]
    public void DifferentEventTypesUseDifferentHandlers()
    {
        var eventBus =
            new EventBus();

        var first =
            new List<int>();

        var second =
            new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event =>
                first.Add(
                    @event.Value));

        eventBus.Subscribe<SecondTestEvent>(
            @event =>
                second.Add(
                    @event.Value));

        eventBus.Publish(
            new TestEvent(10));

        eventBus.Publish(
            new SecondTestEvent(20));

        eventBus.DispatchPending();

        Assert.Equal(
            new[]
            {
                10
            },
            first);

        Assert.Equal(
            new[]
            {
                20
            },
            second);
    }

    [Fact]
    public void DisposedSubscriptionStopsHandler()
    {
        var eventBus =
            new EventBus();

        var received =
            new List<int>();

        var subscription =
            eventBus.Subscribe<TestEvent>(
                @event =>
                    received.Add(
                        @event.Value));

        subscription.Dispose();

        eventBus.Publish(
            new TestEvent(42));

        eventBus.DispatchPending();

        Assert.Empty(
            received);
    }

    [Fact]
    public void DisposingOneSubscriptionDoesNotAffectOtherHandlers()
    {
        var eventBus =
            new EventBus();

        var first =
            new List<int>();

        var second =
            new List<int>();

        var firstSubscription =
            eventBus.Subscribe<TestEvent>(
                @event =>
                    first.Add(
                        @event.Value));

        eventBus.Subscribe<TestEvent>(
            @event =>
                second.Add(
                    @event.Value));

        firstSubscription.Dispose();

        eventBus.Publish(
            new TestEvent(42));

        eventBus.DispatchPending();

        Assert.Empty(
            first);

        Assert.Equal(
            new[]
            {
                42
            },
            second);
    }

    [Fact]
    public void EventWithoutHandlersIsIgnored()
    {
        var eventBus =
            new EventBus();

        eventBus.Publish(
            new TestEvent(42));

        eventBus.DispatchPending();

        Assert.Equal(
            0,
            eventBus.PendingCount);
    }

    [Fact]
    public void ClearPendingRemovesEvents()
    {
        var eventBus =
            new EventBus();

        eventBus.Publish(
            new TestEvent(1));

        eventBus.Publish(
            new TestEvent(2));

        eventBus.ClearPending();

        Assert.Equal(
            0,
            eventBus.PendingCount);
    }

    [Fact]
    public void EventPublishedDuringDispatchIsProcessed()
    {
        var eventBus =
            new EventBus();

        var received =
            new List<int>();

        eventBus.Subscribe<TestEvent>(
            @event =>
            {
                received.Add(
                    @event.Value);

                if (@event.Value == 1)
                {
                    eventBus.Publish(
                        new TestEvent(2));
                }
            });

        eventBus.Publish(
            new TestEvent(1));

        eventBus.DispatchPending();

        Assert.Equal(
            new[]
            {
                1,
                2
            },
            received);

        Assert.Equal(
            0,
            eventBus.PendingCount);
    }

    [Fact]
    public void HandlerCanDisposeItsOwnSubscription()
    {
        var eventBus =
            new EventBus();

        var received =
            new List<int>();

        EventSubscription? subscription = null;

        subscription =
            eventBus.Subscribe<TestEvent>(
                @event =>
                {
                    received.Add(
                        @event.Value);

                    subscription!.Dispose();
                });

        eventBus.Publish(
            new TestEvent(1));

        eventBus.Publish(
            new TestEvent(2));

        eventBus.DispatchPending();

        Assert.Equal(
            new[]
            {
                1
            },
            received);
    }

    [Fact]
    public void DisposingSubscriptionTwiceIsSafe()
    {
        var eventBus =
            new EventBus();

        var subscription =
            eventBus.Subscribe<TestEvent>(
                _ =>
                {
                });

        subscription.Dispose();
        subscription.Dispose();

        Assert.True(
            true);
    }

    [Fact]
    public void DispatchStatisticsReportHandlerFailure()
    {
        using var eventBus = new EventBus();

        eventBus.Subscribe<TestEvent>(
            @event =>
            {
                if (@event.Value == 2)
                {
                    throw new InvalidOperationException(
                        "Handler failed.");
                }
            });

        eventBus.Publish(new TestEvent(1));
        eventBus.Publish(new TestEvent(2));
        eventBus.Publish(new TestEvent(3));

        Assert.Throws<InvalidOperationException>(
            () => eventBus.DispatchPending());

        Assert.Equal(
            new EventDispatchStatistics(
                3, 2, 1, 1, false, true),
            eventBus.LastDispatchStatistics!.Value);
    }

    [Fact]
    public void DispatchStatisticsReportLimitExceeded()
    {
        using var eventBus = new EventBus(2);

        eventBus.Publish(new TestEvent(1));
        eventBus.Publish(new TestEvent(2));
        eventBus.Publish(new TestEvent(3));

        Assert.Throws<InvalidOperationException>(
            () => eventBus.DispatchPending());

        Assert.Equal(
            new EventDispatchStatistics(
                3, 2, 2, 1, true, false),
            eventBus.LastDispatchStatistics!.Value);

        eventBus.DispatchPending();

        Assert.Equal(
            new EventDispatchStatistics(
                1, 1, 1, 0, false, false),
            eventBus.LastDispatchStatistics!.Value);
    }

    [Fact]
    public void DispatchStatisticsIncludeCascadedEvents()
    {
        using var eventBus = new EventBus();

        Assert.Null(eventBus.LastDispatchStatistics);

        eventBus.Subscribe<TestEvent>(
            @event =>
            {
                if (@event.Value == 1)
                {
                    eventBus.Publish(new TestEvent(2));
                }
            });

        eventBus.Publish(new TestEvent(1));
        eventBus.DispatchPending();

        Assert.Equal(
            new EventDispatchStatistics(
                1, 2, 2, 0, false, false),
            eventBus.LastDispatchStatistics!.Value);
    }

    [Fact]
    public void DispatchDoesNotAllocateHandlerSnapshots()
    {
        using var eventBus = new EventBus();

        var received = 0;

        eventBus.Subscribe<TestEvent>(
            @event => received += @event.Value);

        // Warm up.
        eventBus.Publish(new TestEvent(1));
        eventBus.DispatchPending();

        const int eventCount = 1000;

        for (var i = 0; i < eventCount; i++)
        {
            eventBus.Publish(new TestEvent(1));
        }

        var before = GC.GetAllocatedBytesForCurrentThread();

        eventBus.DispatchPending();

        var after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(eventCount + 1, received);
        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void NonConcreteSubscriptionTypesAreRejected()
    {
        using var eventBus = new EventBus();

        Assert.Throws<ArgumentException>(
            () => eventBus.Subscribe<IEvent>(_ => { }));

        Assert.Throws<ArgumentException>(
            () => eventBus.Subscribe<AbstractRoutingEvent>(_ => { }));

        Assert.Throws<ArgumentException>(
            () => eventBus.HasSubscribers<IEvent>());

        Assert.Throws<ArgumentException>(
            () => eventBus.HasSubscribers<AbstractRoutingEvent>());
    }

    [Fact]
    public void StructEventsAreDeliveredCorrectly()
    {
        using var eventBus = new EventBus();

        var received = 0;

        eventBus.Subscribe<StructRoutingEvent>(
            @event => received = @event.Value);

        eventBus.Publish(new StructRoutingEvent(42));
        eventBus.DispatchPending();

        Assert.Equal(42, received);
    }

    [Fact]
    public void DerivedEventsAreNotDeliveredToBaseSubscribers()
    {
        using var eventBus = new EventBus();

        var baseCount = 0;
        var derivedCount = 0;

        eventBus.Subscribe<BaseRoutingEvent>(
            _ => baseCount++);

        eventBus.Subscribe<DerivedRoutingEvent>(
            _ => derivedCount++);

        BaseRoutingEvent @event = new DerivedRoutingEvent();

        eventBus.Publish(@event);
        eventBus.DispatchPending();

        Assert.Equal(0, baseCount);
        Assert.Equal(1, derivedCount);

        eventBus.Publish(new BaseRoutingEvent());
        eventBus.DispatchPending();

        Assert.Equal(1, baseCount);
        Assert.Equal(1, derivedCount);
    }

    [Fact]
    public void PublishUsesRuntimeEventType()
    {
        using var eventBus = new EventBus();

        var received = 0;

        eventBus.Subscribe<TestEvent>(
            @event => received = @event.Value);

        IEvent @event = new TestEvent(42);

        eventBus.Publish(@event);
        eventBus.DispatchPending();

        Assert.Equal(42, received);
    }

    private class BaseRoutingEvent : IEvent
    {
    }

    private sealed class DerivedRoutingEvent : BaseRoutingEvent
    {
    }

    private abstract class AbstractRoutingEvent : IEvent
    {
    }

    private readonly record struct StructRoutingEvent(
        int Value) : IEvent;
}