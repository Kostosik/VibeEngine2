namespace Engine.Core.Events;

public readonly record struct EventDispatchStatistics(
    int InitialPendingCount,
    int DequeuedCount,
    int CompletedCount,
    int RemainingPendingCount,
    bool LimitExceeded,
    bool HandlerFailed)
{
    public bool IsSuccessful =>
        !LimitExceeded && !HandlerFailed;
}