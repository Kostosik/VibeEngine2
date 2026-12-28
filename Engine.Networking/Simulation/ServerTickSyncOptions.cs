namespace Engine.Networking.Simulation;

public sealed class ServerTickSyncOptions
{
    public TimeSpan PublishInterval { get; init; } =
        TimeSpan.FromMilliseconds(100);

    internal void Validate()
    {
        if (PublishInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(PublishInterval));
        }
    }
}