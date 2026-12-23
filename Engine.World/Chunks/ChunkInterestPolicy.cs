namespace Engine.Worlds.Chunks;

public readonly record struct ChunkInterestPolicy
{
    public ChunkInterestPolicy(
        ChunkInterestRange residency,
        ChunkInterestRange simulation,
        ChunkInterestRange presentation)
    {
        ValidateContained(
            residency,
            simulation,
            nameof(simulation));

        ValidateContained(
            residency,
            presentation,
            nameof(presentation));

        Residency = residency;
        Simulation = simulation;
        Presentation = presentation;
    }

    public ChunkInterestRange Residency { get; }

    public ChunkInterestRange Simulation { get; }

    public ChunkInterestRange Presentation { get; }

    private static void ValidateContained(
        ChunkInterestRange residency,
        ChunkInterestRange range,
        string parameterName)
    {
        if (!range.IsEnabled)
        {
            return;
        }

        if (!residency.IsEnabled ||
            range.EnterRadius > residency.EnterRadius ||
            range.RetainRadius > residency.RetainRadius)
        {
            throw new ArgumentException(
                "Interest range must be contained " +
                "within the residency range.",
                parameterName);
        }
    }
}