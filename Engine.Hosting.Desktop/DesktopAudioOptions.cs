using Engine.Audio;

namespace Engine.Hosting.Desktop;

public sealed class DesktopAudioOptions
{
    public AudioAvailabilityMode Mode { get; init; } =
        AudioAvailabilityMode.Required;

    /// <summary>
    /// Selects the audio data loading mechanism.
    /// </summary>
    public DesktopAudioDataMode DataMode { get; init; } =
        DesktopAudioDataMode.Standalone;

    /// <summary>
    /// Creates a new audio device.
    /// Ownership is transferred to the host.
    /// </summary>
    public Func<IAudioDevice>? DeviceFactory { get; init; }
}