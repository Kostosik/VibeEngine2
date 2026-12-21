namespace Engine.Core.Events;
/// <summary>
/// Provides deferred, synchronous event delivery in FIFO order.
/// </summary>
/// <remarks>
/// The event bus is not thread-safe.
/// Subscription changes made during delivery take effect
/// for subsequent events.
/// The current event uses a stable snapshot of its handlers.
/// Reentrant dispatch and disposal during dispatch are prohibited.
/// /// Events are routed by their exact runtime type.
/// Subscriptions require concrete event types.
/// Polymorphic event delivery is not supported.
/// </remarks>
public sealed class EventBus : IDisposable
{
    private bool _isDispatching;
    private readonly Queue<IEvent> _events = new();
    public const int DefaultMaxEventsPerDispatch = 100_000;

    private readonly Dictionary<
        Type,
        Action<IEvent>[]> _handlers = new();

    private bool _disposed;
    public int PendingCount => _events.Count;
    public int MaxEventsPerDispatch { get; }

    public EventDispatchStatistics? LastDispatchStatistics
    {
        get;
        private set;
    }

    public bool HasSubscribers<TEvent>()
        where TEvent : IEvent
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var eventType = GetSubscriptionEventType<TEvent>();

        return _handlers.ContainsKey(eventType);
    }

    public EventBus()
    : this(DefaultMaxEventsPerDispatch)
    {
    }

    public EventBus(int maxEventsPerDispatch)
    {
        if (maxEventsPerDispatch <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxEventsPerDispatch));
        }

        MaxEventsPerDispatch = maxEventsPerDispatch;
    }

    private static Type GetSubscriptionEventType<TEvent>()
    where TEvent : IEvent
    {
        var eventType = typeof(TEvent);

        if (eventType.IsInterface || eventType.IsAbstract)
        {
            throw new ArgumentException(
                $"Event subscriptions require a concrete event type. " +
                $"'{eventType.Name}' is not concrete.");
        }

        return eventType;
    }

    public EventSubscription Subscribe<TEvent>(
    Action<TEvent> handler)
    where TEvent : IEvent
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(handler);

        var eventType = GetSubscriptionEventType<TEvent>();

        Action<IEvent> wrapper =
            @event => handler((TEvent)@event);

        if (_handlers.TryGetValue(eventType, out var handlers))
        {
            var updated = new Action<IEvent>[handlers.Length + 1];

            Array.Copy(handlers, updated, handlers.Length);

            updated[^1] = wrapper;

            _handlers[eventType] = updated;
        }
        else
        {
            _handlers.Add(
                eventType,
                new[] { wrapper });
        }

        return new EventSubscription(
            () => Unsubscribe(eventType, wrapper));
    }

    public void Publish<TEvent>(
        TEvent @event)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(@event);
        ObjectDisposedException.ThrowIf(_disposed, this);
        _events.Enqueue(
            @event);
    }

    /// <summary>
    /// Dispatches pending events in FIFO order, including events
    /// published by handlers during dispatch.
    /// </summary>
    /// <remarks>
    /// Dispatch stops immediately if a handler throws.
    /// The original exception is propagated to the caller.
    /// The current event is not retried, and remaining handlers
    /// for that event are not invoked.
    /// Pending events remain in the queue.
    /// Dispatch does not roll back handler side effects.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Dispatch is reentrant or the event dispatch limit is exceeded.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    /// The event bus has been disposed.
    /// </exception>
    public void DispatchPending()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_isDispatching)
        {
            throw new InvalidOperationException(
                "Event bus does not support reentrant dispatch.");
        }

        _isDispatching = true;

        var initialPendingCount = _events.Count;
        var dequeuedCount = 0;
        var completedCount = 0;
        var limitExceeded = false;
        var handlerFailed = false;

        try
        {
            while (_events.Count > 0)
            {
                if (dequeuedCount >= MaxEventsPerDispatch)
                {
                    limitExceeded = true;

                    throw new InvalidOperationException(
                        $"Event dispatch limit of {MaxEventsPerDispatch} " +
                        $"events exceeded. Pending events: {_events.Count}.");
                }

                var @event = _events.Dequeue();

                dequeuedCount++;

                try
                {
                    Dispatch(@event);

                    completedCount++;
                }
                catch
                {
                    handlerFailed = true;
                    throw;
                }
            }
        }
        finally
        {
            LastDispatchStatistics = new EventDispatchStatistics(
                initialPendingCount,
                dequeuedCount,
                completedCount,
                _events.Count,
                limitExceeded,
                handlerFailed);

            _isDispatching = false;
        }
    }

    public void ClearSubscriptions()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _handlers.Clear();
    }

    public void ClearPending()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _events.Clear();
    }

    private void Dispatch(IEvent @event)
    {
        var eventType = @event.GetType();

        if (!_handlers.TryGetValue(eventType, out var handlers))
        {
            return;
        }

        foreach (var handler in handlers)
        {
            handler(@event);
        }
    }

    private void Unsubscribe(
    Type eventType,
    Action<IEvent> handler)
    {
        if (!_handlers.TryGetValue(eventType, out var handlers))
        {
            return;
        }

        var index = Array.IndexOf(handlers, handler);

        if (index < 0)
        {
            return;
        }

        if (handlers.Length == 1)
        {
            _handlers.Remove(eventType);
            return;
        }

        var updated = new Action<IEvent>[handlers.Length - 1];

        Array.Copy(
            handlers,
            0,
            updated,
            0,
            index);

        Array.Copy(
            handlers,
            index + 1,
            updated,
            index,
            handlers.Length - index - 1);

        _handlers[eventType] = updated;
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
                "Event bus cannot be disposed during dispatch.");
        }

        _events.Clear();
        _handlers.Clear();

        _disposed = true;
    }
}