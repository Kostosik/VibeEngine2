using Engine.Audio.Data;
using Engine.Audio.Loading;
using Engine.Content.Loading;

namespace Engine.Runtime.Audio.Content;

public static class AudioContentLoaderRegistryExtensions
{
    public static void RegisterAudioLoaders(
        this IContentLoaderRegistry registry,
        AudioLoader? loader = null)
    {
        ArgumentNullException.ThrowIfNull(registry);

        registry.Register<AudioData>(
            new AudioDataContentLoader(loader));
    }
}