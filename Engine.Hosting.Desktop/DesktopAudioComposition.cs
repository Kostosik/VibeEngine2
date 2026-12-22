using Engine.Audio;
using Engine.Audio.Null;
using Engine.Core.Assets;

namespace Engine.Hosting.Desktop;

internal static class DesktopAudioComposition
{
    internal static IAudioManager? Create(
        IAssetSource assets,
        DesktopAudioOptions options)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(options);

        var device = CreateDevice(options);

        if (device is null)
        {
            return null;
        }

        try
        {
            return new AudioManager(assets, device);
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