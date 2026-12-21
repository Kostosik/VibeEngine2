namespace Engine.Networking.Sessions;

public sealed class NetworkSessionPollOptions
{
    public int MaximumLifecycleEventsPerKind { get; init; } = 256;

    public int MaximumPacketsPerUpdate { get; init; } = 256;

    internal void Validate()
    {
        if (MaximumLifecycleEventsPerKind <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumLifecycleEventsPerKind));
        if (MaximumPacketsPerUpdate <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaximumPacketsPerUpdate));
    }
}
