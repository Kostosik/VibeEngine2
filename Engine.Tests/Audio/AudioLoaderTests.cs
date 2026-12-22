using Engine.Audio.Data;
using Engine.Audio.Loading;
using Engine.Core.Assets;

namespace Engine.Tests.Audio;

public sealed class AudioLoaderTests
{
    [Fact]
    public void Decode_UsesCustomDecoder()
    {
        var loader = new AudioLoader(
            new IAudioDecoder[]
            {
                new TestDecoder(".custom")
            });

        var result = loader.Decode(
            new byte[] { 1, 2, 3 },
            new AssetPath("test.custom"));

        Assert.Equal(8000, result.SampleRate);
        Assert.Equal(AudioFormat.Mono8, result.Format);
        Assert.Equal(3, result.FrameCount);
    }

    [Fact]
    public void Decode_RejectsUnsupportedFormat()
    {
        var loader = new AudioLoader();

        Assert.Throws<NotSupportedException>(
            () => loader.Decode(
                new byte[] { 1 },
                new AssetPath("test.unknown")));
    }

    [Fact]
    public void Decode_RejectsAmbiguousDecoders()
    {
        var loader = new AudioLoader(
            new IAudioDecoder[]
            {
                new TestDecoder(".wav")
            });

        Assert.Throws<InvalidOperationException>(
            () => loader.Decode(
                new byte[] { 1 },
                new AssetPath("test.wav")));
    }

    private sealed class TestDecoder : IAudioDecoder
    {
        private readonly string _extension;

        public TestDecoder(string extension)
        {
            _extension = extension;
        }

        public bool CanDecode(AssetPath path)
        {
            return string.Equals(
                Path.GetExtension(path.Value),
                _extension,
                StringComparison.OrdinalIgnoreCase);
        }

        public AudioData Decode(
            ReadOnlyMemory<byte> data,
            AssetPath path)
        {
            return new AudioData(
                8000,
                AudioFormat.Mono8,
                data);
        }
    }
}