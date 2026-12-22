using Engine.Audio.Data;
using Engine.Core.Assets;

namespace Engine.Audio.Loading;
/// <summary>
/// Decodes audio asset data independently of an audio device.
/// </summary>
/// <remarks>
/// Implementations must support concurrent calls to
/// CanDecode and Decode and must not require a specific
/// execution thread.
/// </remarks>
public interface IAudioDecoder
{
    bool CanDecode(AssetPath path);

    AudioData Decode(
        ReadOnlyMemory<byte> data,
        AssetPath path);
}