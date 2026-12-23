using Engine.Audio;
using Engine.Audio.Data;
using Engine.Audio.Null;
using Engine.Core.Assets;
using Engine.Hosting.Desktop;

namespace Engine.Tests.Audio;

public sealed class DesktopAudioCompositionTests
{
    private readonly IAssetSource _assets =
        new TestAssetSource();

    [Fact]
    public void Create_RejectsUnsupportedDataMode()
    {
        var factoryCalls = 0;

        Assert.Throws<ArgumentOutOfRangeException>(
            () => DesktopAudioComposition.Create(
                _assets,
                new DesktopAudioOptions
                {
                    DataMode = (DesktopAudioDataMode)999,
                    DeviceFactory = () =>
                    {
                        factoryCalls++;
                        return new NullAudioDevice();
                    }
                }));

        Assert.Equal(0, factoryCalls);
    }

    [Fact]
    public void Create_ContentPipeline_RequiresContentManager()
    {
        var factoryCalls = 0;

        Assert.Throws<InvalidOperationException>(
            () => DesktopAudioComposition.Create(
                _assets,
                new DesktopAudioOptions
                {
                    DataMode = DesktopAudioDataMode.ContentPipeline,
                    DeviceFactory = () =>
                    {
                        factoryCalls++;
                        return new NullAudioDevice();
                    }
                }));

        Assert.Equal(0, factoryCalls);
    }

    [Theory]
    [InlineData(AudioAvailabilityMode.Required)]
    [InlineData(AudioAvailabilityMode.Optional)]
    public void Create_UsesConfiguredDevice(
        AudioAvailabilityMode mode)
    {
        var device = new NullAudioDevice();
        var factoryCalls = 0;

        using (var audio = DesktopAudioComposition.Create(
            _assets,
            new DesktopAudioOptions
            {
                Mode = mode,
                DeviceFactory = () =>
                {
                    factoryCalls++;
                    return device;
                }
            }))
        {
            Assert.NotNull(audio);
            Assert.Equal(1, factoryCalls);
            Assert.Equal(
                device.Capabilities,
                audio.Capabilities);

            using var buffer = device.CreateBuffer(
                CreateAudioData());

            using var source = audio.CreateSource(buffer);

            source.Play();

            Assert.Equal(
                AudioPlaybackState.Playing,
                source.State);
        }

        // Менеджер должен освободить переданное устройство.
        Assert.Throws<ObjectDisposedException>(
            () => device.CreateBuffer(CreateAudioData()));
    }

    [Fact]
    public void Create_Required_PropagatesUnavailableDevice()
    {
        var expected = new AudioDeviceUnavailableException(
            "Device unavailable.");

        var actual =
            Assert.Throws<AudioDeviceUnavailableException>(
                () => DesktopAudioComposition.Create(
                    _assets,
                    new DesktopAudioOptions
                    {
                        Mode = AudioAvailabilityMode.Required,
                        DeviceFactory = () => throw expected
                    }));

        Assert.Same(expected, actual);
    }

    [Fact]
    public void Create_Optional_FallsBackToNullAudio()
    {
        using var audio = DesktopAudioComposition.Create(
            _assets,
            new DesktopAudioOptions
            {
                Mode = AudioAvailabilityMode.Optional,
                DeviceFactory = () =>
                    throw new AudioDeviceUnavailableException(
                        "Device unavailable.")
            });

        Assert.NotNull(audio);

        Assert.Equal(
            AudioCapabilities.None,
            audio.Capabilities);

        using var listener = audio.CreateListener();

        audio.Update();
    }

    [Theory]
    [InlineData(AudioAvailabilityMode.Required)]
    [InlineData(AudioAvailabilityMode.Optional)]
    public void Create_PropagatesUnexpectedFailure(
        AudioAvailabilityMode mode)
    {
        var expected = new InvalidOperationException(
            "Backend initialization failed.");

        var actual = Assert.Throws<InvalidOperationException>(
            () => DesktopAudioComposition.Create(
                _assets,
                new DesktopAudioOptions
                {
                    Mode = mode,
                    DeviceFactory = () => throw expected
                }));

        Assert.Same(expected, actual);
    }

    [Fact]
    public void Create_Disabled_DoesNotInvokeFactory()
    {
        var factoryCalls = 0;

        using var audio = DesktopAudioComposition.Create(
            _assets,
            new DesktopAudioOptions
            {
                Mode = AudioAvailabilityMode.Disabled,
                DeviceFactory = () =>
                {
                    factoryCalls++;

                    throw new InvalidOperationException();
                }
            });

        Assert.Null(audio);
        Assert.Equal(0, factoryCalls);
    }

    [Fact]
    public void Create_Disabled_DoesNotRequireFactory()
    {
        using var audio = DesktopAudioComposition.Create(
            _assets,
            new DesktopAudioOptions
            {
                Mode = AudioAvailabilityMode.Disabled,
                DataMode = DesktopAudioDataMode.ContentPipeline
            });

        Assert.Null(audio);
    }

    [Theory]
    [InlineData(AudioAvailabilityMode.Required)]
    [InlineData(AudioAvailabilityMode.Optional)]
    public void Create_RejectsMissingFactory(
        AudioAvailabilityMode mode)
    {
        Assert.Throws<InvalidOperationException>(
            () => DesktopAudioComposition.Create(
                _assets,
                new DesktopAudioOptions
                {
                    Mode = mode
                }));
    }

    [Theory]
    [InlineData(AudioAvailabilityMode.Required)]
    [InlineData(AudioAvailabilityMode.Optional)]
    public void Create_RejectsNullDevice(
        AudioAvailabilityMode mode)
    {
        Assert.Throws<InvalidOperationException>(
            () => DesktopAudioComposition.Create(
                _assets,
                new DesktopAudioOptions
                {
                    Mode = mode,
                    DeviceFactory = () => null!
                }));
    }

    private static AudioData CreateAudioData()
    {
        return new AudioData(
            8000,
            AudioFormat.Mono8,
            new byte[8000]);
    }

    private sealed class TestAssetSource : IAssetSource
    {
        public ReadOnlyMemory<byte> Load(AssetPath path)
        {
            throw new NotSupportedException();
        }
    }
}