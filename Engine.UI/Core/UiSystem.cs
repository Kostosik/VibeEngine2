using Engine.Core.Application;
using Engine.Core.Events;
using Engine.Core.Math;
using Engine.Graphics;
using Engine.Graphics.Resources;
using Engine.Input;
using Engine.Input.Cursors;
using Engine.UI.Actions;
using Engine.UI.Assets;
using Engine.UI.Input;
using Engine.UI.Layout;
using Engine.UI.Screens;
using Engine.UI.Styling;

namespace Engine.UI.Core;

public sealed class UiSystem :
    IUiRuntime,
    IInputConsumption
{
    private bool _disposed;
    private readonly UiRenderContext _renderContext;
    public UiOverlayLayer Overlays { get; }
    private int _width;
    private int _height;
    private readonly UiLayoutContext _layoutContext;
    public UiScreenManager Screens { get; }
    private readonly UiInputRouter? _inputRouter;
    private readonly UiTooltipController? _tooltipController;
    public UiFocusManager Focus { get; }
    public UiActionRuntime? ActionRuntime { get; private set; }

    private void Layout()
    {
        var viewport =
            new Vector2(
                _width,
                _height);

        Root.Measure(
            _layoutContext,
            viewport);

        Root.Arrange(
            new UiRect(
                0.0f,
                0.0f,
                _width,
                _height));
    }
    public UiSystem(
        IGraphicsDevice graphics,
        int width,
        int height,
        IPointerInput? pointer = null,
        ITextInput? textInput = null,
        ICursorService? cursor = null,
        UiTheme? theme = null)
    {
        ArgumentNullException.ThrowIfNull(graphics);

        if (width <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(width));

        if (height <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(height));

        _width = width;
        _height = height;

        Theme =
            theme ??
            new UiTheme();
        _layoutContext =
    new UiLayoutContext(
        graphics.Fonts,
        Theme);

        if (!Theme.DefaultFont.IsValid)
        {
            Theme.DefaultFont =
                graphics.Fonts.DefaultFont;
        }

        Root = new UiRoot();
        Root.ConsumesPointerInput = false;
        Overlays = new UiOverlayLayer();
        Overlays.ConsumesPointerInput = false;
        Root.AddChild(Overlays);

        Focus = new UiFocusManager();

        Root.FocusManager = Focus;

        Screens = new UiScreenManager(Focus);
        Screens.Root.ConsumesPointerInput = false;
        Root.AddChild(Screens.Root);

        _renderContext =
            new UiRenderContext(
                graphics,
                Theme);

        if (pointer is not null &&
            textInput is not null)
        {
            _inputRouter =
                new UiInputRouter(
                    Root,
                    pointer,
                    textInput,
                    Focus,
                    cursor);
            _tooltipController = new UiTooltipController(
                Overlays,
                Theme);
        }
    }

    public UiActionRuntime ConfigureActions(
    EventBus events,
    ITextureResourceManager? textures = null)
    {
        EnsureNotDisposed();

        ArgumentNullException.ThrowIfNull(events);

        if (ActionRuntime is not null)
        {
            throw new InvalidOperationException(
                "UI action runtime is already configured.");
        }

        ActionRuntime = new UiActionRuntime(
            events,
            textures);

        return ActionRuntime;
    }
    public UiAssetInstance LoadAsset(UiAsset asset)
    {
        EnsureNotDisposed();

        ArgumentNullException.ThrowIfNull(asset);

        var runtime = ActionRuntime ??
            throw new InvalidOperationException(
                "UI action runtime is not configured.");

        return runtime.Load(asset);
    }

    public UiAssetInstance AddAsset(
    UiAsset asset,
    UiContainer? parent = null)
    {
        EnsureNotDisposed();

        parent ??= Root;

        if (!IsAttachedToRoot(parent))
        {
            throw new InvalidOperationException(
                "The parent does not belong to this UI system.");
        }

        var instance = LoadAsset(asset);

        instance.Root.ConsumesPointerInput = false;

        parent.AddChild(instance.Root);

        return instance;
    }

    private bool IsAttachedToRoot(UiWidget widget)
    {
        var current = widget;

        while (current.Parent is not null)
        {
            current = current.Parent;
        }

        return ReferenceEquals(current, Root);
    }
    public UiRoot Root { get; }

    public UiTheme Theme { get; }

    public void ShowOverlay(
    UiWidget widget,
    Vector2 position)
    {
        EnsureNotDisposed();
        Overlays.Show(
            widget,
            position);
    }
    private bool _focusConsumedKeyboardInput;
    public bool ConsumesKeyboardInput =>
    !_disposed &&
    (_focusConsumedKeyboardInput ||
     Focus.ConsumesKeyboardInput);

    public bool ConsumesPointerInput =>
            !_disposed &&
            _inputRouter?.ConsumesPointerInput == true;
    private InputDeviceCategory _blockedDevices;
    private InputDeviceCategory _frameBlockedDevices;
    private bool _updating;

    public InputDeviceCategory BlockedDevices
    {
        get => _blockedDevices;

        set
        {
            _blockedDevices = value;

            if (_updating)
            {
                _frameBlockedDevices |= value;
            }
        }
    }

    public InputDeviceCategory ConsumedDevices
    {
        get
        {
            if (_disposed)
            {
                return InputDeviceCategory.None;
            }

            var devices =
                _blockedDevices | _frameBlockedDevices;

            if (ConsumesKeyboardInput)
            {
                devices |= InputDeviceCategory.Keyboard;
            }

            if (ConsumesPointerInput)
            {
                devices |= InputDeviceCategory.Mouse;
            }

            return devices;
        }
    }
  
    public void HideOverlay(
        UiWidget widget)
    {
        EnsureNotDisposed();
        Overlays.Hide(
            widget);
    }

    public void AddOverlay(
    UiWidget widget)
    {
        EnsureNotDisposed();
        ArgumentNullException.ThrowIfNull(
            widget);

        Overlays.AddChild(
            widget);
    }

    public bool RemoveOverlay(
        UiWidget widget)
    {
        EnsureNotDisposed();
        ArgumentNullException.ThrowIfNull(
            widget);

        return Overlays.RemoveChild(
            widget);
    }

    public void ClearOverlays()
    {
        _tooltipController?.Reset();

        Overlays.ClearChildren();
    }

    public void Resize(
        int width,
        int height)
    {
        EnsureNotDisposed();
        if (width <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(width));

        if (height <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(height));

        _width = width;
        _height = height;
    }

    public void Update(double deltaSeconds)
    {
        EnsureNotDisposed();

        _frameBlockedDevices = _blockedDevices;

        _focusConsumedKeyboardInput =
            Focus.ConsumesKeyboardInput;

        _updating = true;

        try
        {
            Layout();

            _inputRouter?.Update(deltaSeconds);

            _focusConsumedKeyboardInput |=
                _inputRouter?.ConsumesKeyboardInput == true;

            Screens.Update(deltaSeconds);

            Root.Update(deltaSeconds);

            if (_inputRouter is not null)
            {
                _tooltipController?.Update(
                    _inputRouter,
                    _layoutContext,
                    deltaSeconds);
            }

            _focusConsumedKeyboardInput |=
                Focus.ConsumesKeyboardInput;
        }
        finally
        {
            _updating = false;
        }
    }

    public void Render()
    {
        EnsureNotDisposed();
        Layout();

        Root.Render(
            _renderContext);
    }
    private void DisposeActionRuntime()
    {
        var runtime = ActionRuntime;

        ActionRuntime = null;

        runtime?.Dispose();
    }
    private void EnsureNotDisposed()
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

        List<Exception>? errors = null;

        void Cleanup(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                (errors ??= new()).Add(exception);
            }
        }

        Cleanup(() => _inputRouter?.Reset());
        Cleanup(Screens.Clear);
        Cleanup(ClearOverlays);
        Cleanup(Root.ClearChildren);
        Cleanup(Focus.Reset);
        Cleanup(DisposeActionRuntime);

        if (errors is not null)
        {
            throw new AggregateException(errors);
        }
    }
}