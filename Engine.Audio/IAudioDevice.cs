using Engine.Audio.Data;

namespace Engine.Audio;

public interface IAudioDevice : IDisposable
{
    /// <summary>
    /// Additional capabilities supported by this audio device.
    /// </summary>
    AudioCapabilities Capabilities => AudioCapabilities.None;
    IAudioBuffer CreateBuffer(AudioData data);

    IAudioSource CreateSource(IAudioBuffer buffer);

    IAudioListener CreateListener();

    /// <summary>
    /// Releases all remaining audio sources without
    /// disposing the device or its buffers.
    /// </summary>
    void ReleaseSources();

    /// <summary>
    /// Validates whether the current execution context
    /// allows operations on this audio device.
    /// </summary>
    void ValidateExecutionContext()
    {
    }
}