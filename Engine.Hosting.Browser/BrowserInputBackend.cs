using Engine.Hosting.Browser.Interop;
using Engine.Input;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Engine.Hosting.Browser;

[SupportedOSPlatform("browser")]
public sealed class BrowserInputBackend :
    IInputBackend,
    IDisposable
{
    private readonly JSObject _keyboard;
    private bool _disposed;

    private BrowserInputBackend(JSObject keyboard)
    {
        ArgumentNullException.ThrowIfNull(keyboard);
        _keyboard = keyboard;
    }

    public static async Task<BrowserInputBackend> CreateAsync(
        string canvasElementId,
        string moduleUrl,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(canvasElementId);
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleUrl);

        await BrowserInputInterop.LoadModuleAsync(
            moduleUrl,
            cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        var keyboard = BrowserInputInterop.CreateKeyboard(
            canvasElementId);

        return new BrowserInputBackend(keyboard);
    }

    public void Update()
    {
        ThrowIfDisposed();

        // Состояние клавиатуры обновляется браузером
        // через DOM-события keydown и keyup.
    }

    public float GetValue(InputBinding binding)
    {
        ThrowIfDisposed();

        if (!binding.IsValid)
        {
            return 0.0f;
        }

        const string prefix = "Keyboard.";

        if (!binding.Path.StartsWith(
                prefix,
                StringComparison.OrdinalIgnoreCase))
        {
            return 0.0f;
        }

        var keyName = binding.Path[prefix.Length..];

        if (string.IsNullOrWhiteSpace(keyName))
        {
            return 0.0f;
        }

        return BrowserInputInterop.IsKeyDown(
            _keyboard,
            keyName)
                ? 1.0f
                : 0.0f;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            BrowserInputInterop.DisposeKeyboard(_keyboard);
        }
        finally
        {
            _keyboard.Dispose();
        }
    }
}