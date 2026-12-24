namespace Engine.Networking.GameSessions.Commands;

internal struct CommandRateBudget
{
    private double _packets;
    private double _bytes;

    private long _timestamp;

    public CommandRateBudget(
        int packetsPerSecond,
        int bytesPerSecond,
        long timestamp)
    {
        _packets = packetsPerSecond;
        _bytes = bytesPerSecond;

        _timestamp = timestamp;
    }

    public bool TryConsume(
        int payloadBytes,
        int packetsPerSecond,
        int bytesPerSecond,
        long timestamp,
        long timestampFrequency)
    {
        var elapsed = Math.Max(
            0,
            timestamp - _timestamp);

        var seconds =
            (double)elapsed / timestampFrequency;

        _timestamp = timestamp;

        _packets = Math.Min(
            packetsPerSecond,
            _packets + seconds * packetsPerSecond);

        _bytes = Math.Min(
            bytesPerSecond,
            _bytes + seconds * bytesPerSecond);

        if (_packets < 1)
        {
            return false;
        }

        _packets -= 1;

        if (_bytes < payloadBytes)
        {
            _bytes = 0;

            return false;
        }

        _bytes -= payloadBytes;

        return true;
    }
}