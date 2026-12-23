using Engine.Audio;
using Engine.Audio.Null;
using Engine.Content;
using Engine.Core.Assets;
using Engine.Audio.Loading;
using Engine.Runtime.Audio.Content;

namespace Engine.Hosting.Desktop;

internal static class DesktopAudioComposition
{
    internal static IAudioManager? Create(
    IAssetSource assets,
    DesktopAudioOptions options,
    IContentManager? content = null)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(options);

        if (options.Mode == AudioAvailabilityMode.Disabled)
        {
            return null;
        }

        var provider = CreateDataProvider(
            assets,
            options,
            content);

        var device = CreateDevice(options);

        if (device is null)
        {
            return null;
        }

        try
        {
            return new AudioManager(provider, device);
        }
        catch (Exception initializationException)
        {
            try
            {
                device.Dispose();
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    "Failed to initialize and dispose audio services.",
                    initializationException,
                    cleanupException);
            }

            throw;
        }
    }

    private static IAudioDataProvider CreateDataProvider(
    IAssetSource assets,
    DesktopAudioOptions options,
    IContentManager? content)
    {
        return options.DataMode switch
        {
            DesktopAudioDataMode.Standalone =>
                new AssetAudioDataProvider(assets),

            DesktopAudioDataMode.ContentPipeline =>
                new ContentAudioDataProvider(
                    content ?? throw new InvalidOperationException(
                        "Content manager is required for audio content pipeline.")),

            _ => throw new ArgumentOutOfRangeException(
                nameof(options.DataMode),
                options.DataMode,
                "Unsupported audio data mode.")
        };
    }

    private static IAudioDevice? CreateDevice(
        DesktopAudioOptions options)
    {
        switch (options.Mode)
        {
            case AudioAvailabilityMode.Disabled:
                return null;

            case AudioAvailabilityMode.Required:
            case AudioAvailabilityMode.Optional:
                break;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(options.Mode),
                    options.Mode,
                    "Unsupported audio availability mode.");
        }

        var factory = options.DeviceFactory
            ?? throw new InvalidOperationException(
                "Audio device factory is not configured.");

        try
        {
            return factory()
                ?? throw new InvalidOperationException(
                    "Audio device factory returned null.");
        }
        catch (AudioDeviceUnavailableException)
            when (options.Mode == AudioAvailabilityMode.Optional)
        {
            return new NullAudioDevice();
        }
    }
}