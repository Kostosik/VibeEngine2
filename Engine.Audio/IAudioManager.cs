using Engine.Core.Assets;

namespace Engine.Audio;

public interface IAudioManager : IDisposable
{
    /// <summary>
    /// Additional capabilities supported by the active audio backend.
    /// </summary>
    AudioCapabilities Capabilities => AudioCapabilities.None;
    IAudioBuffer Load(AssetPath path);

    IAudioSource CreateSource(IAudioBuffer buffer);

    IAudioSource Play(IAudioBuffer buffer);

    /// <summary>
    /// Plays a sound and automatically releases its
    /// source after playback completes.
    /// </summary>
    void PlayOneShot(IAudioBuffer buffer);

    /// <summary>
    /// Updates managed playback and releases
    /// completed audio sources.
    /// </summary>
    void Update();

    IAudioListener CreateListener();
}