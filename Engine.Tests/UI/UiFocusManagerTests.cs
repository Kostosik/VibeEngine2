using Engine.Input;
using Engine.UI.Controls;
using Engine.UI.Core;
using Engine.UI.Input;
using Engine.Core.Math;
namespace Engine.Tests.UI;

public sealed class UiFocusManagerTests
{
    [Fact]
    public void Update_WhenFocusBecomesUnavailable_PreservesKeyboardConsumption()
    {
        var root = new UiRoot();

        var widget = new FocusTrackingWidget();

        root.AddChild(widget);

        var focus = new UiFocusManager();

        var router = new UiInputRouter(
            root,
            new TestPointerInput(),
            new TestTextInput(),
            focus);

        focus.SetFocus(widget);

        router.Update();

        Assert.True(router.ConsumesKeyboardInput);

        widget.Visible = false;

        router.Update();

        Assert.Null(focus.FocusedWidget);
        Assert.False(router.ConsumesKeyboardInput);
    }

    [Fact]
    public void Reset_ClearsFocusAndScopes()
    {
        var root = new UiRoot();
        var panel = new UiPanel();
        var widget = new FocusTrackingWidget();

        root.AddChild(panel);
        panel.AddChild(widget);

        var focus = new UiFocusManager();

        _ = new UiInputRouter(
            root,
            new TestPointerInput(),
            new TestTextInput(),
            focus);

        focus.EnterScope(panel, widget);

        Assert.Same(panel, focus.ActiveScope);
        Assert.Same(widget, focus.FocusedWidget);

        focus.Reset();

        Assert.Null(focus.ActiveScope);
        Assert.Null(focus.FocusedWidget);
        Assert.False(widget.IsFocused);
        Assert.Equal(1, widget.FocusLostCount);

        focus.Reset();

        Assert.Equal(1, widget.FocusLostCount);
    }

    [Fact]
    public void FocusedWidget_WhenParentBecomesInvisible_LosesFocus()
    {
        var root =
            new UiRoot();

        var parent =
            new UiPanel();

        var button =
            new UiButton("Test");

        root.AddChild(
            parent);

        parent.AddChild(
            button);

        var focus =
            new UiFocusManager();

        _ =
            new UiInputRouter(
                root,
                new TestPointerInput(),
                new TestTextInput(),
                focus);

        focus.SetFocus(
            button);

        Assert.Same(
            button,
            focus.FocusedWidget);

        parent.Visible =
            false;

        focus.ValidateFocus();

        Assert.Null(
            focus.FocusedWidget);

        Assert.False(
            button.IsFocused);
    }

    [Theory]
    [InlineData(TextInputKey.Up)]
    [InlineData(TextInputKey.Down)]
    [InlineData(TextInputKey.Enter)]
    [InlineData(TextInputKey.Escape)]
    public void Navigation_ConsumesKeyboardInput(
    TextInputKey key)
    {
        var root = new UiRoot();

        var button = new UiButton("Test");

        root.AddChild(button);

        var focus = new UiFocusManager();

        var textInput = new TestTextInput();

        var router = new UiInputRouter(
            root,
            new TestPointerInput(),
            textInput,
            focus);

        focus.SetFocus(button);

        Assert.False(button.ConsumesKeyboardInput);

        textInput.PressedKey = key;

        router.Update();

        Assert.True(router.ConsumesKeyboardInput);

        textInput.PressedKey = null;

        router.Update();

        Assert.False(router.ConsumesKeyboardInput);
    }

    [Theory]
    [InlineData(TextInputKey.Up)]
    [InlineData(TextInputKey.Down)]
    [InlineData(TextInputKey.Enter)]
    [InlineData(TextInputKey.Escape)]
    public void Navigation_WithoutFocusableWidgets_DoesNotConsumeInput(
    TextInputKey key)
    {
        var root = new UiRoot();

        var focus = new UiFocusManager();

        var textInput = new TestTextInput
        {
            PressedKey = key
        };

        var router = new UiInputRouter(
            root,
            new TestPointerInput(),
            textInput,
            focus);

        router.Update();

        Assert.False(router.ConsumesKeyboardInput);
    }

    [Fact]
    public void FocusedWidget_WhenParentBecomesDisabled_LosesFocus()
    {
        var root =
            new UiRoot();

        var parent =
            new UiPanel();

        var button =
            new UiButton("Test");

        root.AddChild(
            parent);

        parent.AddChild(
            button);

        var focus =
            new UiFocusManager();

        _ =
            new UiInputRouter(
                root,
                new TestPointerInput(),
                new TestTextInput(),
                focus);

        focus.SetFocus(
            button);

        parent.Enabled =
            false;

        focus.ValidateFocus();

        Assert.Null(
            focus.FocusedWidget);

        Assert.False(
            button.IsFocused);
    }

    private sealed class TestPointerInput :
        IPointerInput
    {
        public Vector2 RelativeDelta { get; set; }
        public Engine.Core.Math.Vector2 Position =>
            Engine.Core.Math.Vector2.Zero;

        public float ScrollDelta =>
            0.0f;

        public bool IsDown(
            InputMouseButton button)
        {
            return false;
        }

        public bool IsPressed(
            InputMouseButton button)
        {
            return false;
        }

        public bool IsReleased(
            InputMouseButton button)
        {
            return false;
        }
    }

    private sealed class TestTextInput :
        ITextInput
    {
        public TextInputKey? PressedKey { get; set; }
        public IReadOnlyList<char> Characters =>
            Array.Empty<char>();

        public bool IsPressed(TextInputKey key)
        {
            return PressedKey == key;
        }
    }
    private sealed class FocusTrackingWidget : UiWidget
    {
        public int FocusLostCount { get; private set; }

        public FocusTrackingWidget()
        {
            Focusable = true;
            ConsumesKeyboardInput = true;
        }

        protected override void OnFocusChanged(bool isFocused)
        {
            if (!isFocused)
            {
                FocusLostCount++;
            }
        }
    }
}