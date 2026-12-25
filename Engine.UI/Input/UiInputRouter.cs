using Engine.Input;
using Engine.Input.Cursors;
using Engine.UI.Controls;
using Engine.UI.Core;

namespace Engine.UI.Input;

public sealed class UiInputRouter
{
    private readonly UiRoot _root;
    private readonly IPointerInput _pointer;
    private readonly ITextInput _textInput;
    private readonly UiFocusManager _focus;
    private readonly ICursorService? _cursor;
    private readonly UiDragDropCoordinator _dragDrop;
    private UiWidget? _middlePressedWidget;
    private UiWidget? _rightPressedWidget;

    private UiWidget? _hoveredWidget;
    private UiWidget? _pressedWidget;

    private UiWidget? _capturedWidget;
    private InputMouseButton? _capturedButton;
    private const double BackspaceRepeatDelay = 0.45;
    private const double BackspaceRepeatInterval = 0.05;

    private double _backspaceRepeatTimer;
    public UiInputRouter(
        UiRoot root,
        IPointerInput pointer,
        ITextInput textInput,
        UiFocusManager focus,
        ICursorService? cursor = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(pointer);
        ArgumentNullException.ThrowIfNull(textInput);
        ArgumentNullException.ThrowIfNull(focus);

        _root = root;
        _dragDrop = new UiDragDropCoordinator(root);
        _pointer = pointer;
        _textInput = textInput;
        _focus = focus;
        _cursor = cursor;

        _focus.SetRoot(
            root);
    }

    public bool IsDragging => _dragDrop.IsDragging;
    public bool ConsumesPointerInput { get; private set; }
    public bool ConsumesKeyboardInput { get; private set; }
    internal UiWidget? HoveredWidget =>
        _hoveredWidget is not null &&
        IsEffectivelyAvailable(_hoveredWidget)
            ? _hoveredWidget
            : null;

    internal Engine.Core.Math.Vector2 PointerPosition =>
        _pointer.Position;

    internal bool IsPointerBusy =>
        _capturedWidget is not null ||
        IsDragging ||
        _pointer.IsDown(InputMouseButton.Left) ||
        _pointer.IsDown(InputMouseButton.Middle) ||
        _pointer.IsDown(InputMouseButton.Right) ||
        MathF.Abs(_pointer.ScrollDelta) > 0.0001f;

    public float DragStartThreshold
    {
        get => _dragDrop.DragStartThreshold;
        set => _dragDrop.DragStartThreshold = value;
    }

    private bool ConsumesPointer(UiWidget? widget)
    {
        if (widget is null ||
            !IsEffectivelyAvailable(widget))
        {
            return false;
        }

        var current = widget;

        while (current is not null)
        {
            if (current.ConsumesPointerInput)
            {
                return true;
            }

            current = current.Parent;
        }

        return false;
    }

    private bool HasPointerConsumption()
    {
        return IsDragging ||
               ConsumesPointer(_capturedWidget) ||
               ConsumesPointer(_pressedWidget) ||
               ConsumesPointer(_middlePressedWidget) ||
               ConsumesPointer(_rightPressedWidget) ||
               ConsumesPointer(_hoveredWidget);
    }

    public void Update(double deltaSeconds = 0.0)
    {
        ConsumesKeyboardInput =
            _focus.ConsumesKeyboardInput;

        UpdatePointer();

        _focus.ValidateFocus();

        ConsumesKeyboardInput |=
            _focus.ConsumesKeyboardInput;

        UpdateNavigation();

        _focus.ValidateFocus();

        ConsumesKeyboardInput |=
            _focus.ConsumesKeyboardInput;

        UpdateTextInput(deltaSeconds);

        ConsumesKeyboardInput |=
            _focus.ConsumesKeyboardInput;
    }

    public void Reset()
    {
        ConsumesKeyboardInput = false;
        _backspaceRepeatTimer = BackspaceRepeatDelay;
        ConsumesPointerInput = false;
        try
        {
            _dragDrop.Cancel();
        }
        finally
        {
            ResetPointerState();
        }
    }

    private void ResetPointerState()
    {
        var hovered = _hoveredWidget;

        _hoveredWidget = null;

        if (_pressedWidget is not null)
        {
            _pressedWidget.IsPressed = false;
            _pressedWidget = null;
        }

        if (_middlePressedWidget is not null)
        {
            _middlePressedWidget.IsPressed = false;
            _middlePressedWidget = null;
        }

        if (_rightPressedWidget is not null)
        {
            _rightPressedWidget.IsPressed = false;
            _rightPressedWidget = null;
        }

        if (_capturedWidget is not null)
        {
            _capturedWidget.IsPressed = false;
        }

        ClearCapture();

        try
        {
            if (hovered is not null)
            {
                hovered.IsHovered = false;

                hovered.RaisePointerLeave(
                    new UiPointerEvent(
                        _pointer.Position));
            }
        }
        finally
        {
            UpdateCursor();
        }
    }
    private void UpdatePointer()
    {
        var position =
            _pointer.Position;

        var leftReleased =
    _pointer.IsReleased(InputMouseButton.Left);

        var consumedBeforeUpdate =
    HasPointerConsumption();

        ValidatePointerTargets();

        var hovered =
            _root.HitTest(
                position);

        UpdateHoveredWidget(
            hovered,
            position);
        var consumedAtTarget =
    HasPointerConsumption();
        if (_pointer.IsPressed(
                InputMouseButton.Left))
        {
            CloseDropdownsOutsideTarget(hovered);
            var pointerEvent =
                new UiPointerEvent(
                    position,
                    InputMouseButton.Left,
                    _pointer.ScrollDelta);

            _pressedWidget =
                hovered;

            if (_pressedWidget is not null)
            {
                RoutePointerEvent(
                    _pressedWidget,
                    pointerEvent,
                    static (
                        widget,
                        @event) =>
                    {
                        widget.RaisePointerDown(
                            @event);
                    });

                if (_pressedWidget is not null &&
                    _pressedWidget.Focusable)
                {
                    _focus.SetFocus(
                        _pressedWidget);
                }

                ApplyCaptureRequest(
                    pointerEvent);
            }
            if (_focus.ActiveScope is null &&
    (hovered is null || !hovered.ConsumesPointerInput))
            {
                _focus.ClearFocus();
            }
            _dragDrop.PointerDown(
                hovered,
                position,
                _capturedWidget);
        }

        if (_pointer.IsPressed(
                InputMouseButton.Middle))
        {
            var pointerEvent =
                new UiPointerEvent(
                    position,
                    InputMouseButton.Middle,
                    _pointer.ScrollDelta);

            _middlePressedWidget =
                hovered;

            if (_middlePressedWidget is not null)
            {
                RoutePointerEvent(
                    _middlePressedWidget,
                    pointerEvent,
                    static (
                        widget,
                        @event) =>
                    {
                        widget.RaisePointerDown(
                            @event);
                    });

                ApplyCaptureRequest(
                    pointerEvent);
            }
        }

        if (_pointer.IsPressed(
                InputMouseButton.Right))
        {
            var pointerEvent =
                new UiPointerEvent(
                    position,
                    InputMouseButton.Right,
                    _pointer.ScrollDelta);

            _rightPressedWidget =
                hovered;

            if (_rightPressedWidget is not null)
            {
                RoutePointerEvent(
                    _rightPressedWidget,
                    pointerEvent,
                    static (
                        widget,
                        @event) =>
                    {
                        widget.RaisePointerDown(
                            @event);
                    });

                ApplyCaptureRequest(
                    pointerEvent);
            }
        }

        if (_capturedWidget is not null &&
            _capturedButton is not null)
        {
            var pointerEvent =
                new UiPointerEvent(
                    position,
                    _capturedButton.Value,
                    _pointer.ScrollDelta);

            RoutePointerEvent(
                _capturedWidget,
                pointerEvent,
                static (
                    widget,
                    @event) =>
                {
                    widget.RaisePointerMove(
                        @event);
                });

            ApplyCaptureRequest(
                pointerEvent);
        }
        else if (_pressedWidget is not null)
        {
            var pointerEvent =
                new UiPointerEvent(
                    position,
                    InputMouseButton.Left,
                    _pointer.ScrollDelta);

            _pressedWidget.RaisePointerMove(
                pointerEvent);
        }
        else if (_middlePressedWidget is not null)
        {
            var pointerEvent =
                new UiPointerEvent(
                    position,
                    InputMouseButton.Middle,
                    _pointer.ScrollDelta);

            _middlePressedWidget.RaisePointerMove(
                pointerEvent);
        }
        else if (_rightPressedWidget is not null)
        {
            var pointerEvent =
                new UiPointerEvent(
                    position,
                    InputMouseButton.Right,
                    _pointer.ScrollDelta);

            _rightPressedWidget.RaisePointerMove(
                pointerEvent);
        }
        else if (_hoveredWidget is not null)
        {
            var pointerEvent =
                new UiPointerEvent(
                    position,
                    InputMouseButton.Left,
                    _pointer.ScrollDelta);

            _hoveredWidget.RaisePointerMove(
                pointerEvent);
        }

        // Новый блок из пункта 3.4
        var wasDragging = _dragDrop.IsDragging;
        var previousDragSource = _dragDrop.SourceWidget;

        var dragStarted = _dragDrop.Update(
            position,
            _pointer.IsDown(InputMouseButton.Left),
            leftReleased,
            _capturedWidget,
            hovered);

        if (dragStarted)
        {
            _capturedWidget = _dragDrop.SourceWidget;
            _capturedButton = InputMouseButton.Left;
        }
        else if (wasDragging &&
                 !_dragDrop.IsDragging &&
                 _capturedButton == InputMouseButton.Left &&
                 ReferenceEquals(
                     _capturedWidget,
                     previousDragSource))
        {
            ClearCapture();
        }

        // Старый код продолжается здесь
        if (leftReleased)
        {
            if (!wasDragging &&
                !dragStarted &&
                !_dragDrop.IsDragging)
            {
                var releaseTarget =
                    _capturedButton ==
                        InputMouseButton.Left
                        ? _capturedWidget
                        : _pressedWidget;

                if (releaseTarget is not null &&
                    IsAttachedToRoot(
                        releaseTarget))
                {
                    var pointerEvent =
                        new UiPointerEvent(
                            position,
                            InputMouseButton.Left,
                            _pointer.ScrollDelta);

                    RoutePointerEvent(
                        releaseTarget,
                        pointerEvent,
                        static (
                            widget,
                            @event) =>
                        {
                            widget.RaisePointerUp(
                                @event);
                        });

                    ApplyCaptureRequest(
                        pointerEvent);
                }
            }

            _dragDrop.PointerReleased(
                position,
                _root.HitTest(position));

            if (_pressedWidget is not null)
            {
                _pressedWidget.IsPressed = false;
            }

            _pressedWidget = null;

            if (_capturedButton ==
                InputMouseButton.Left)
            {
                ClearCapture();
            }
        }

        if (_pointer.IsReleased(
                InputMouseButton.Middle))
        {
            var releaseTarget =
                _capturedButton ==
                    InputMouseButton.Middle
                    ? _capturedWidget
                    : _middlePressedWidget;

            if (releaseTarget is not null &&
                IsAttachedToRoot(
                    releaseTarget))
            {
                var pointerEvent =
                    new UiPointerEvent(
                        position,
                        InputMouseButton.Middle,
                        _pointer.ScrollDelta);

                RoutePointerEvent(
                    releaseTarget,
                    pointerEvent,
                    static (
                        widget,
                        @event) =>
                    {
                        widget.RaisePointerUp(
                            @event);
                    });

                ApplyCaptureRequest(
                    pointerEvent);
            }

            _middlePressedWidget =
                null;

            if (_capturedButton ==
                InputMouseButton.Middle)
            {
                ClearCapture();
            }
        }

        if (_pointer.IsReleased(
                InputMouseButton.Right))
        {
            var releaseTarget =
                _capturedButton ==
                    InputMouseButton.Right
                    ? _capturedWidget
                    : _rightPressedWidget;

            if (releaseTarget is not null &&
                IsAttachedToRoot(
                    releaseTarget))
            {
                var pointerEvent =
                    new UiPointerEvent(
                        position,
                        InputMouseButton.Right,
                        _pointer.ScrollDelta);

                RoutePointerEvent(
                    releaseTarget,
                    pointerEvent,
                    static (
                        widget,
                        @event) =>
                    {
                        widget.RaisePointerUp(
                            @event);
                    });

                ApplyCaptureRequest(
                    pointerEvent);
            }

            _rightPressedWidget =
                null;

            if (_capturedButton ==
                InputMouseButton.Right)
            {
                ClearCapture();
            }
        }

        if (_hoveredWidget is not null &&
            MathF.Abs(
                _pointer.ScrollDelta) >
            0.0001f)
        {
            var pointerEvent =
                new UiPointerEvent(
                    position,
                    InputMouseButton.Middle,
                    _pointer.ScrollDelta);

            RoutePointerEvent(
                _hoveredWidget,
                pointerEvent,
                static (
                    widget,
                    @event) =>
                {
                    widget.RaisePointerWheel(
                        @event);
                });
        }
        ConsumesPointerInput =
            consumedBeforeUpdate ||
            consumedAtTarget ||
            HasPointerConsumption();
        UpdateCursor();
    }

    private void ValidatePointerTargets()
    {
        if (_hoveredWidget is not null &&
            !IsAttachedToRoot(_hoveredWidget))
        {
            _hoveredWidget.IsHovered = false;
            _hoveredWidget = null;
        }

        if (_pressedWidget is not null &&
            (!IsAttachedToRoot(_pressedWidget) ||
             !IsEffectivelyAvailable(_pressedWidget)))
        {
            _pressedWidget.IsPressed = false;
            _pressedWidget = null;
        }

        if (_middlePressedWidget is not null &&
            (!IsAttachedToRoot(_middlePressedWidget) ||
             !IsEffectivelyAvailable(_middlePressedWidget)))
        {
            _middlePressedWidget.IsPressed = false;
            _middlePressedWidget = null;
        }

        if (_rightPressedWidget is not null &&
            (!IsAttachedToRoot(_rightPressedWidget) ||
             !IsEffectivelyAvailable(_rightPressedWidget)))
        {
            _rightPressedWidget.IsPressed = false;
            _rightPressedWidget = null;
        }

        if (_capturedWidget is not null &&
            (!IsAttachedToRoot(_capturedWidget) ||
             !IsEffectivelyAvailable(_capturedWidget)))
        {
            _capturedWidget.IsPressed = false;
            _capturedWidget = null;
            _capturedButton = null;
        }
    }

    private void CloseDropdownsOutsideTarget(
    UiWidget? target)
    {
        CloseDropdownsOutsideTarget(
            _root,
            target);
    }

    private static void CloseDropdownsOutsideTarget(
        UiWidget current,
        UiWidget? target)
    {
        if (current is UiDropdown dropdown)
        {
            dropdown.ClosePopupIfPointerOutside(target);
        }

        if (current is not UiContainer container)
        {
            return;
        }

        for (var i = 0; i < container.Children.Count; i++)
        {
            CloseDropdownsOutsideTarget(
                container.Children[i],
                target);
        }
    }

    private bool IsEffectivelyAvailable(
        UiWidget widget)
    {
        var current = widget;

        while (current is not null)
        {
            if (!current.Visible ||
                !current.Enabled)
            {
                return false;
            }

            if (ReferenceEquals(
                    current,
                    _root))
            {
                return true;
            }

            current = current.Parent;
        }

        return false;
    }

    private bool IsAttachedToRoot(
        UiWidget widget)
    {
        var current =
            widget;

        while (current is not null)
        {
            if (ReferenceEquals(
                    current,
                    _root))
            {
                return true;
            }

            current =
                current.Parent;
        }

        return false;
    }

    private void UpdateCursor()
    {
        if (_cursor is null)
        {
            return;
        }

        var widget =
            _capturedWidget ??
            _hoveredWidget;

        var shape =
            widget?.Cursor ??
            CursorShape.Default;

        if (_cursor.Current == shape)
        {
            return;
        }

        _cursor.Set(
            shape);
    }

    private void UpdateHoveredWidget(
        UiWidget? hovered,
        Engine.Core.Math.Vector2 position)
    {
        if (ReferenceEquals(
                hovered,
                _hoveredWidget))
        {
            return;
        }

        var pointerEvent =
            new UiPointerEvent(
                position);

        if (_hoveredWidget is not null)
        {
            _hoveredWidget.IsHovered =
                false;

            _hoveredWidget.RaisePointerLeave(
                pointerEvent);
        }

        _hoveredWidget =
            hovered;

        if (_hoveredWidget is not null)
        {
            _hoveredWidget.IsHovered =
                true;

            _hoveredWidget.RaisePointerEnter(
                pointerEvent);
        }
    }

    private void RoutePointerEvent(
        UiWidget target,
        UiPointerEvent pointer,
        Action<UiWidget, UiPointerEvent> action)
    {
        var current =
            target;

        while (current is not null)
        {
            action(
                current,
                pointer);

            if (pointer.CaptureRequested)
            {
                _capturedWidget =
                    current;

                _capturedButton =
                    pointer.Button;

                pointer.CaptureRequested =
                    false;
            }

            if (pointer.ReleaseCaptureRequested)
            {
                if (ReferenceEquals(
                        _capturedWidget,
                        current) &&
                    _capturedButton ==
                    pointer.Button)
                {
                    ClearCapture();
                }

                pointer.ReleaseCaptureRequested =
                    false;
            }

            if (pointer.Handled)
            {
                break;
            }

            current =
                current.Parent;
        }
    }

    private void ApplyCaptureRequest(
        UiPointerEvent pointer)
    {
        if (pointer.CaptureRequested)
        {
            pointer.CaptureRequested = false;
        }

        if (pointer.ReleaseCaptureRequested)
        {
            if (_capturedButton ==
                pointer.Button)
            {
                ClearCapture();
            }

            pointer.ReleaseCaptureRequested = false;
        }
    }

    private void ClearCapture()
    {
        _capturedWidget = null;
        _capturedButton = null;
    }

    private void UpdateNavigation()
    {
        var focused =
            _focus.FocusedWidget;

        if (_textInput.IsPressed(
                TextInputKey.Left) &&
            focused is not null)
        {
            var keyEvent =
                new UiKeyEvent(
                    TextInputKey.Left);

            RouteKeyEvent(
                focused,
                keyEvent);
        }

        if (_textInput.IsPressed(
                TextInputKey.Right) &&
            focused is not null)
        {
            var keyEvent =
                new UiKeyEvent(
                    TextInputKey.Right);

            RouteKeyEvent(
                focused,
                keyEvent);
        }

        if (_textInput.IsPressed(
        TextInputKey.Home) &&
    focused is not null)
        {
            var keyEvent =
                new UiKeyEvent(
                    TextInputKey.Home);

            RouteKeyEvent(
                focused,
                keyEvent);
        }

        if (_textInput.IsPressed(
                TextInputKey.End) &&
            focused is not null)
        {
            var keyEvent =
                new UiKeyEvent(
                    TextInputKey.End);

            RouteKeyEvent(
                focused,
                keyEvent);
        }

        if (_textInput.IsPressed(TextInputKey.Up))
        {
            var keyEvent =
                CreateFocusedKeyEvent(TextInputKey.Up);

            if (!keyEvent.Handled)
            {
                MoveFocus(forward: false);
            }
        }

        if (_textInput.IsPressed(TextInputKey.Down))
        {
            var keyEvent =
                CreateFocusedKeyEvent(TextInputKey.Down);

            if (!keyEvent.Handled)
            {
                MoveFocus(forward: true);
            }
        }

        if (_textInput.IsPressed(TextInputKey.Enter))
        {
            _focus.ValidateFocus();

            if (_focus.FocusedWidget is not null)
            {
                ConsumesKeyboardInput = true;

                _focus.Activate();
            }
        }

        if (_textInput.IsPressed(
                TextInputKey.Escape))
        {
            if (_dragDrop.Cancel())
            {
                ConsumesKeyboardInput = true;
                if (_capturedButton == InputMouseButton.Left)
                {
                    ClearCapture();
                }

                return;
            }

            var keyEvent =
                new UiKeyEvent(
                    TextInputKey.Escape);

            focused =
                _focus.FocusedWidget;

            if (focused is not null)
            {
                RouteKeyEvent(
                    focused,
                    keyEvent);
            }

            if (!keyEvent.Handled)
            {
                var target =
                    _root.HitTest(
                        _pointer.Position);

                if (target is not null &&
                    !ReferenceEquals(
                        target,
                        focused))
                {
                    RouteKeyEvent(
                        target,
                        keyEvent);
                }
            }

            if (!keyEvent.Handled &&
                _focus.FocusedWidget is not null)
            {
                ConsumesKeyboardInput = true;

                _focus.ClearFocus();
            }
        }
    }

    private UiKeyEvent CreateFocusedKeyEvent(
        TextInputKey key)
    {
        var keyEvent =
            new UiKeyEvent(key);

        var focused =
            _focus.FocusedWidget;

        if (focused is not null)
        {
            RouteKeyEvent(
                focused,
                keyEvent);
        }

        return keyEvent;
    }

    private void RouteKeyEvent(
        UiWidget target,
        UiKeyEvent keyEvent)
    {
        var current =
            target;

        while (current is not null)
        {
            current.RaiseKeyEvent(
                keyEvent);

            if (keyEvent.Handled)
            {
                ConsumesKeyboardInput = true;

                break;
            }

            current =
                current.Parent;
        }
    }
    private void MoveFocus(bool forward)
    {
        var previous = _focus.FocusedWidget;

        if (forward)
        {
            _focus.MoveNext();
        }
        else
        {
            _focus.MovePrevious();
        }

        ConsumesKeyboardInput |=
            previous is not null ||
            _focus.FocusedWidget is not null;
    }
    private void UpdateTextInput(
    double deltaSeconds)
    {
        var focused = _focus.FocusedWidget;

        if (focused is null)
        {
            _backspaceRepeatTimer = BackspaceRepeatDelay;
            return;
        }

        foreach (var character in _textInput.Characters)
        {
            focused.RaiseTextInput(character);
        }

        if (_textInput.IsPressed(TextInputKey.Backspace))
        {
            // Первое удаление выполняется немедленно.
            focused.RaiseKeyPressed(TextInputKey.Backspace);

            _backspaceRepeatTimer = BackspaceRepeatDelay;
        }
        else if (_textInput.IsDown(TextInputKey.Backspace))
        {
            // Повторяем удаление после начальной задержки.
            _backspaceRepeatTimer -= Math.Max(
                0.0,
                deltaSeconds);

            while (_backspaceRepeatTimer <= 0.0)
            {
                focused.RaiseKeyPressed(
                    TextInputKey.Backspace);

                _backspaceRepeatTimer +=
                    BackspaceRepeatInterval;
            }
        }
        else
        {
            _backspaceRepeatTimer = 0.0;
        }

        if (_textInput.IsPressed(TextInputKey.Delete))
        {
            focused.RaiseKeyPressed(TextInputKey.Delete);
        }
    }
}