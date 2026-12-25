using Engine.Input;

namespace Engine.Tests.Input;

public sealed class ActionInputTests
{
    [Fact]
    public void ConsumedTransientBinding_ResumesNextFrame()
    {
        var backend = new TestInputBackend();
        var map = new InputActionMap();

        var action = new InputAction("Zoom");
        var binding = new InputBinding("Mouse.Scroll");

        map.Bind(action, binding);

        var input = new ActionInput(backend, map);

        backend.Set(binding, 1.0f);

        input.UpdateBackend();
        input.UpdateActions(InputDeviceCategory.Mouse);

        Assert.Equal(0.0f, input.GetValue(action));
        Assert.False(input.IsDown(action));

        backend.Set(binding, 2.0f);

        input.Update();

        Assert.Equal(2.0f, input.GetValue(action));
        Assert.True(input.IsPressed(action));

        backend.Set(binding, -1.0f);

        input.Update();

        Assert.Equal(-1.0f, input.GetValue(action));

        backend.Set(binding, 0.0f);

        input.Update();

        Assert.True(input.IsReleased(action));
    }

    [Fact]
    public void UnboundSuppressedBinding_DoesNotRetainState()
    {
        var backend = new TestInputBackend();
        var map = new InputActionMap();

        var action = new InputAction("Move");
        var binding = new InputBinding("Keyboard.W");

        map.Bind(action, binding);

        var input = new ActionInput(backend, map);

        backend.Set(binding, 1.0f);

        input.UpdateBackend();
        input.UpdateActions(InputDeviceCategory.Keyboard);

        Assert.False(input.IsDown(action));

        map.Unbind(action);
        input.Update();

        map.Bind(action, binding);
        input.Update();

        Assert.True(input.IsPressed(action));
        Assert.True(input.IsDown(action));
    }

    [Fact]
    public void ConsumedDevice_DoesNotSuppressOtherBindings()
    {
        var backend = new TestInputBackend();
        var map = new InputActionMap();

        var action = new InputAction("Move");

        var keyboard =
            new InputBinding("Keyboard.W");

        var gamepad =
            new InputBinding("Gamepad.LeftStick.Y");

        map.Bind(action, keyboard);
        map.Bind(action, gamepad);

        var input = new ActionInput(backend, map);

        backend.Set(keyboard, 1.0f);
        backend.Set(gamepad, -0.75f);

        input.Update();

        Assert.Equal(1.0f, input.GetValue(action));

        input.UpdateBackend();
        input.UpdateActions(InputDeviceCategory.Keyboard);

        Assert.Equal(-0.75f, input.GetValue(action));
        Assert.True(input.IsDown(action));
        Assert.False(input.IsPressed(action));
        Assert.False(input.IsReleased(action));

        input.Update();

        Assert.Equal(-0.75f, input.GetValue(action));

        backend.Set(gamepad, 0.0f);
        input.Update();

        Assert.True(input.IsReleased(action));
        Assert.False(input.IsDown(action));
    }

    [Fact]
    public void BindingPressedWhileConsumed_DoesNotActivateAction()
    {
        var backend = new TestInputBackend();
        var map = new InputActionMap();

        var action = new InputAction("Attack");
        var binding = new InputBinding("Mouse.Left");

        map.Bind(action, binding);

        var input = new ActionInput(backend, map);

        input.Update();

        backend.Set(binding, 1.0f);

        input.UpdateBackend();
        input.UpdateActions(InputDeviceCategory.Mouse);

        Assert.False(input.IsPressed(action));
        Assert.False(input.IsDown(action));
        Assert.False(input.IsReleased(action));

        input.Update();

        Assert.False(input.IsPressed(action));
        Assert.False(input.IsDown(action));

        backend.Set(binding, 0.0f);
        input.Update();

        backend.Set(binding, 1.0f);
        input.Update();

        Assert.True(input.IsPressed(action));
    }

    [Fact]
    public void ConsumedBinding_RemainsSuppressedUntilReleased()
    {
        var backend = new TestInputBackend();
        var map = new InputActionMap();

        var action = new InputAction("Move");
        var binding = new InputBinding("Keyboard.W");

        map.Bind(action, binding);

        var input = new ActionInput(backend, map);

        backend.Set(binding, 1.0f);
        input.Update();

        Assert.True(input.IsPressed(action));
        Assert.True(input.IsDown(action));

        input.UpdateBackend();
        input.UpdateActions(InputDeviceCategory.Keyboard);

        Assert.True(input.IsReleased(action));
        Assert.False(input.IsDown(action));

        input.Update();

        Assert.False(input.IsDown(action));
        Assert.False(input.IsPressed(action));
        Assert.False(input.IsReleased(action));

        backend.Set(binding, 0.0f);
        input.Update();

        Assert.False(input.IsDown(action));

        backend.Set(binding, 1.0f);
        input.Update();

        Assert.True(input.IsPressed(action));
        Assert.True(input.IsDown(action));
    }

    [Fact]
    public void NewlyBoundAction_IsVisibleAfterNextUpdate()
    {
        var backend = new TestInputBackend();
        var map = new InputActionMap();
        var input = new ActionInput(backend, map);

        input.Update();

        var action = new InputAction("Move");
        var binding = new InputBinding("Keyboard.W");

        backend.Set(binding, 1.0f);
        map.Bind(action, binding);

        // Привязка добавлена посреди кадра:
        // текущее состояние ещё не изменилось.
        Assert.False(input.IsDown(action));
        Assert.Equal(0.0f, input.GetValue(action));
        Assert.False(input.IsPressed(action));

        input.Update();

        Assert.True(input.IsDown(action));
        Assert.True(input.IsPressed(action));
        Assert.Equal(1.0f, input.GetValue(action));
    }

    [Fact]
    public void IsReleased_ReturnsTrue_WhenActiveActionIsUnbound()
    {
        var backend = new TestInputBackend();

        var action = new InputAction("Build");
        var binding = new InputBinding("Mouse.Left");

        var map = new InputActionMap();
        map.Bind(action, binding);

        backend.Set(binding, 1.0f);

        var input = new ActionInput(backend, map);

        input.Update();

        Assert.True(input.IsDown(action));

        map.Unbind(action);
        input.Update();

        Assert.True(input.IsReleased(action));
        Assert.False(input.IsDown(action));

        input.Update();

        Assert.False(input.IsReleased(action));
    }

    [Fact]
    public void IsDown_ReturnsTrue_WhenBindingIsActive()
    {
        var backend = new TestInputBackend();

        var action = new InputAction("MoveUp");
        var binding = new InputBinding("Keyboard.W");

        var map = new InputActionMap();

        map.Bind(action, binding);

        backend.Set(binding, 1.0f);

        var input = new ActionInput(
            backend,
            map);

        input.Update();

        Assert.True(input.IsDown(action));
    }

    [Fact]
    public void IsPressed_ReturnsTrue_OnTransitionFromUpToDown()
    {
        var backend = new TestInputBackend();

        var action = new InputAction("Build");
        var binding = new InputBinding("Mouse.Left");

        var map = new InputActionMap();

        map.Bind(action, binding);

        var input = new ActionInput(
            backend,
            map);

        input.Update();

        Assert.False(input.IsPressed(action));

        backend.Set(binding, 1.0f);

        input.Update();

        Assert.True(input.IsPressed(action));
        Assert.True(input.IsDown(action));

        input.Update();

        Assert.False(input.IsPressed(action));
        Assert.True(input.IsDown(action));
    }

    [Fact]
    public void IsReleased_ReturnsTrue_OnTransitionFromDownToUp()
    {
        var backend = new TestInputBackend();

        var action = new InputAction("Build");
        var binding = new InputBinding("Mouse.Left");

        var map = new InputActionMap();

        map.Bind(action, binding);

        backend.Set(binding, 1.0f);

        var input = new ActionInput(
            backend,
            map);

        input.Update();

        Assert.False(input.IsReleased(action));

        backend.Clear();

        input.Update();

        Assert.True(input.IsReleased(action));
        Assert.False(input.IsDown(action));

        input.Update();

        Assert.False(input.IsReleased(action));
    }

    [Fact]
    public void GetValue_ReturnsBindingValue()
    {
        var backend = new TestInputBackend();

        var action = new InputAction("Zoom");
        var binding = new InputBinding("Mouse.Scroll");

        var map = new InputActionMap();

        map.Bind(action, binding);

        backend.Set(binding, 2.5f);

        var input = new ActionInput(
            backend,
            map);

        input.Update();

        Assert.Equal(
            2.5f,
            input.GetValue(action));
    }

    [Fact]
    public void Action_CanHaveMultipleBindings()
    {
        var backend = new TestInputBackend();

        var action = new InputAction("MoveUp");

        var keyboardBinding =
            new InputBinding("Keyboard.W");

        var gamepadBinding =
            new InputBinding("Gamepad.LeftStick.Up");

        var map = new InputActionMap();

        map.Bind(action, keyboardBinding);
        map.Bind(action, gamepadBinding);

        backend.Set(
            gamepadBinding,
            0.75f);

        var input = new ActionInput(
            backend,
            map);

        input.Update();

        Assert.Equal(
            0.75f,
            input.GetValue(action));
    }

    [Fact]
    public void MultipleBindings_UseStrongestValue()
    {
        var backend = new TestInputBackend();

        var action = new InputAction("MoveUp");

        var keyboardBinding =
            new InputBinding("Keyboard.W");

        var gamepadBinding =
            new InputBinding("Gamepad.LeftStick.Up");

        var map = new InputActionMap();

        map.Bind(action, keyboardBinding);
        map.Bind(action, gamepadBinding);

        backend.Set(
            keyboardBinding,
            0.4f);

        backend.Set(
            gamepadBinding,
            0.8f);

        var input = new ActionInput(
            backend,
            map);

        input.Update();

        Assert.Equal(
            0.8f,
            input.GetValue(action));
    }

    [Fact]
    public void NegativeAnalogValue_IsPreserved()
    {
        var backend = new TestInputBackend();

        var action = new InputAction("MoveHorizontal");

        var binding =
            new InputBinding("Gamepad.LeftStick.X");

        var map = new InputActionMap();

        map.Bind(action, binding);

        backend.Set(
            binding,
            -0.75f);

        var input = new ActionInput(
            backend,
            map);

        input.Update();

        Assert.Equal(
            -0.75f,
            input.GetValue(action));
    }

    [Fact]
    public void UnboundAction_ReturnsZero()
    {
        var backend = new TestInputBackend();

        var action = new InputAction("Unknown");

        var map = new InputActionMap();

        var input = new ActionInput(
            backend,
            map);

        input.Update();

        Assert.False(input.IsDown(action));
        Assert.False(input.IsPressed(action));
        Assert.False(input.IsReleased(action));
        Assert.Equal(
            0.0f,
            input.GetValue(action));
    }
}