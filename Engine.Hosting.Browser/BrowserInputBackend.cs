using Engine.Core.Math;
using Engine.Hosting.Browser.Interop;
using Engine.Input;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Engine.Hosting.Browser;

[SupportedOSPlatform("browser")]
public sealed class BrowserInputBackend :
    IInputBackend,
    IPointerInput,
    IDisposable
{
    private readonly JSObject _keyboard;
    private readonly JSObject _pointer;

    private Vector2 _position;
    private Vector2 _relativeDelta;
    private float _scrollDelta;

    private bool _leftButton;
    private bool _previousLeftButton;

    private bool _rightButton;
    private bool _previousRightButton;

    private bool _middleButton;
    private bool _previousMiddleButton;

    private bool _disposed;

    private BrowserInputBackend(
        JSObject keyboard,
        JSObject pointer)
    {
        ArgumentNullException.ThrowIfNull(keyboard);
        ArgumentNullException.ThrowIfNull(pointer);

        _keyboard = keyboard;
        _pointer = pointer;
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

        JSObject? keyboard = null;
        JSObject? pointer = null;

        try
        {
            keyboard = BrowserInputInterop.CreateKeyboard(
                canvasElementId);

            pointer = BrowserInputInterop.CreatePointer(
                canvasElementId);

            return new BrowserInputBackend(
                keyboard,
                pointer);
        }
        catch
        {
            DisposeCreatedObject(
                pointer,
                BrowserInputInterop.DisposePointer);

            DisposeCreatedObject(
                keyboard,
                BrowserInputInterop.DisposeKeyboard);

            throw;
        }
    }

    public void Update()
    {
        ThrowIfDisposed();

        _previousLeftButton = _leftButton;
        _previousRightButton = _rightButton;
        _previousMiddleButton = _middleButton;

        BrowserInputInterop.UpdatePointer(_pointer);

        _position = new Vector2(
            BrowserInputInterop.GetPointerPositionX(_pointer),
            BrowserInputInterop.GetPointerPositionY(_pointer));

        _relativeDelta = new Vector2(
            BrowserInputInterop.GetPointerRelativeDeltaX(_pointer),
            BrowserInputInterop.GetPointerRelativeDeltaY(_pointer));

        _scrollDelta =
            BrowserInputInterop.GetPointerScrollDelta(_pointer);

        // DOM button indices:
        // 0 = Left, 1 = Middle, 2 = Right.
        _leftButton =
            BrowserInputInterop.IsPointerButtonDown(_pointer, 0);

        _middleButton =
            BrowserInputInterop.IsPointerButtonDown(_pointer, 1);

        _rightButton =
            BrowserInputInterop.IsPointerButtonDown(_pointer, 2);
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

    public Vector2 Position
    {
        get
        {
            ThrowIfDisposed();
            return _position;
        }
    }

    public Vector2 RelativeDelta
    {
        get
        {
            ThrowIfDisposed();
            return _relativeDelta;
        }
    }

    public float ScrollDelta
    {
        get
        {
            ThrowIfDisposed();
            return _scrollDelta;
        }
    }

    public bool IsDown(InputMouseButton button)
    {
        ThrowIfDisposed();
        return GetButtonState(button, previous: false);
    }

    public bool IsPressed(InputMouseButton button)
    {
        ThrowIfDisposed();

        return GetButtonState(button, previous: false) &&
               !GetButtonState(button, previous: true);
    }

    public bool IsReleased(InputMouseButton button)
    {
        ThrowIfDisposed();

        return !GetButtonState(button, previous: false) &&
               GetButtonState(button, previous: true);
    }

    private bool GetButtonState(
        InputMouseButton button,
        bool previous)
    {
        return button switch
        {
            InputMouseButton.Left =>
                previous ? _previousLeftButton : _leftButton,

            InputMouseButton.Right =>
                previous ? _previousRightButton : _rightButton,

            InputMouseButton.Middle =>
                previous ? _previousMiddleButton : _middleButton,

            _ => false
        };
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }

    private static void DisposeCreatedObject(
        JSObject? instance,
        Action<JSObject> dispose)
    {
        if (instance is null)
        {
            return;
        }

        try
        {
            dispose(instance);
        }
        catch
        {
            // Сохраняем исходную ошибку создания backend.
        }

        try
        {
            instance.Dispose();
        }
        catch
        {
            // Сохраняем исходную ошибку создания backend.
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        var errors = new List<Exception>();

        TryCleanup(
            () => BrowserInputInterop.DisposePointer(_pointer),
            errors);

        TryCleanup(_pointer.Dispose, errors);

        TryCleanup(
            () => BrowserInputInterop.DisposeKeyboard(_keyboard),
            errors);

        TryCleanup(_keyboard.Dispose, errors);

        _position = Vector2.Zero;
        _relativeDelta = Vector2.Zero;
        _scrollDelta = 0.0f;

        _leftButton = false;
        _previousLeftButton = false;
        _rightButton = false;
        _previousRightButton = false;
        _middleButton = false;
        _previousMiddleButton = false;

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "Browser input resources could not be released.",
                errors);
        }
    }

    private static void TryCleanup(
        Action cleanup,
        List<Exception> errors)
    {
        try
        {
            cleanup();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }
    }
}