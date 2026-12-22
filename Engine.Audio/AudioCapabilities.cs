namespace Engine.Audio;

[Flags]
public enum AudioCapabilities
{
    None = 0,
    AudioOutput = 1 << 0,
    SpatialAudio = 1 << 1
}