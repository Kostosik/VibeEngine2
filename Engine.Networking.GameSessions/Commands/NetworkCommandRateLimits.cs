namespace Engine.Networking.GameSessions.Commands;

public sealed class NetworkCommandRateLimits
{
    public int MaxPacketsPerSecondPerConnection { get; init; }
        = 120;

    public int MaxBytesPerSecondPerConnection { get; init; }
        = 128 * 1024;

    public int MaxPacketsPerSecond { get; init; }
        = 8192;

    public int MaxBytesPerSecond { get; init; }
        = 8 * 1024 * 1024;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxPacketsPerSecondPerConnection);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxBytesPerSecondPerConnection);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxPacketsPerSecond);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            MaxBytesPerSecond);

        if (MaxPacketsPerSecondPerConnection >
            MaxPacketsPerSecond)
        {
            throw new ArgumentException(
                "Connection packet rate exceeds session rate.");
        }

        if (MaxBytesPerSecondPerConnection >
            MaxBytesPerSecond)
        {
            throw new ArgumentException(
                "Connection byte rate exceeds session rate.");
        }
    }
}