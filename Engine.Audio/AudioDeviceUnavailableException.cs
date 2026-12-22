namespace Engine.Audio;

/// <summary>
/// Indicates that an audio device could not be opened
/// because the requested audio output is unavailable.
/// </summary>
public sealed class AudioDeviceUnavailableException
    : InvalidOperationException
{
    public AudioDeviceUnavailableException(string message)
        : base(message)
    {
    }

    public AudioDeviceUnavailableException(
        string message,
        Exception innerException)
        : base(message, innerException)
    {
    }
}