using Engine.Core.Math;
using Engine.Input;
using Engine.UI.Controls;
using Engine.UI.Core;
using Engine.UI.Input;
using Engine.UI.Layout;

namespace Engine.Tests.UI.Controls;

public sealed class UiTextBoxTests
{
    [Fact]
    public void ClickingEmptyArea_ClearsTextBoxFocus()
    {
        var root = new UiRoot
        {
            ConsumesPointerInput = false
        };

        var textBox = new UiTextBox("abc");

        root.AddChild(textBox);
        root.Arrange(new UiRect(0, 0, 800, 600));

        var pointer = new EmptyPointerInput();
        var textInput = new TestTextInput();
        var focus = new UiFocusManager();

        var router = new UiInputRouter(
            root,
            pointer,
            textInput,
            focus);

        focus.SetFocus(textBox);

        Assert.True(textBox.IsFocused);
        Assert.True(focus.ConsumesKeyboardInput);

        pointer.Position = new Vector2(500, 400);
        pointer.LeftDown = true;
        pointer.LeftPressed = true;

        router.Update();

        Assert.Null(focus.FocusedWidget);
        Assert.False(textBox.IsFocused);
        Assert.False(focus.ConsumesKeyboardInput);

        pointer.LeftPressed = false;
        pointer.LeftDown = false;
        pointer.LeftReleased = true;

        router.Update();

        pointer.Position = new Vector2(20, 20);
        pointer.LeftDown = true;
        pointer.LeftPressed = true;

        router.Update();

        Assert.Same(textBox, focus.FocusedWidget);
        Assert.True(textBox.IsFocused);
        Assert.True(focus.ConsumesKeyboardInput);

        pointer.LeftPressed = false;

        textInput.SetCharacters('X');

        router.Update();

        Assert.Contains("X", textBox.Text);
    }

    [Fact]
    public void InsertText_ReplacesSelectedText()
    {
        var root = new UiRoot();
        var textBox = new UiTextBox("abc");

        root.AddChild(textBox);
        root.Arrange(new UiRect(0, 0, 300, 60));

        var pointer = new EmptyPointerInput
        {
            Position = new Vector2(1, 20),
            LeftDown = true,
            LeftPressed = true
        };

        var textInput = new TestTextInput();
        var focus = new UiFocusManager();

        var router = new UiInputRouter(
            root,
            pointer,
            textInput,
            focus);

        router.Update();

        pointer.LeftPressed = false;
        pointer.Position = new Vector2(50, 20);

        router.Update(1.0 / 60.0);

        pointer.LeftDown = false;
        pointer.LeftReleased = true;

        router.Update();

        Assert.Equal("abc", textBox.SelectedText);

        textBox.InsertText("XY");

        Assert.Equal("XY", textBox.Text);
        Assert.Equal(2, textBox.CursorIndex);
        Assert.False(textBox.HasSelection);
    }

    [Fact]
    public void InsertText_UsesCursorAndRespectsMaxLength()
    {
        var root = new UiRoot();

        var textBox = new UiTextBox("abcd")
        {
            MaxLength = 5
        };

        root.AddChild(textBox);

        var pointer = new EmptyPointerInput();
        var textInput = new TestTextInput();
        var focus = new UiFocusManager();

        var router = new UiInputRouter(
            root,
            pointer,
            textInput,
            focus);

        focus.SetFocus(textBox);

        textInput.Press(TextInputKey.Left);
        router.Update();

        textInput.Release();

        textInput.Press(TextInputKey.Left);
        router.Update();

        textInput.Release();

        textBox.InsertText("XYZ");

        Assert.Equal("abXcd", textBox.Text);
        Assert.Equal(3, textBox.CursorIndex);
    }

    [Fact]
    public void CursorNavigation_AllowsInsertionInMiddleOfText()
    {
        var root =
            new UiRoot();

        var textBox =
            new UiTextBox("abc");

        root.AddChild(
            textBox);

        root.Arrange(
            new UiRect(
                0.0f,
                0.0f,
                300.0f,
                60.0f));

        var pointer =
            new EmptyPointerInput();

        var textInput =
            new TestTextInput();

        var focus =
            new UiFocusManager();

        var router =
            new UiInputRouter(
                root,
                pointer,
                textInput,
                focus);

        focus.SetFocus(
            textBox);

        Assert.Equal(
            3,
            textBox.CursorIndex);

        textInput.Press(
            TextInputKey.Left);

        router.Update();

        Assert.Equal(
            2,
            textBox.CursorIndex);

        textInput.Release();

        textInput.SetCharacters(
            'X');

        router.Update();

        Assert.Equal(
            "abXc",
            textBox.Text);

        Assert.Equal(
            3,
            textBox.CursorIndex);
    }

    [Fact]
    public void Backspace_RepeatsWhileHeld()
    {
        var root = new UiRoot();
        var textBox = new UiTextBox("abcdef");

        root.AddChild(textBox);

        var pointer = new EmptyPointerInput();
        var textInput = new TestTextInput();
        var focus = new UiFocusManager();

        var router = new UiInputRouter(
            root,
            pointer,
            textInput,
            focus);

        focus.SetFocus(textBox);

        textInput.Press(TextInputKey.Backspace);
        router.Update();

        Assert.Equal("abcde", textBox.Text);

        textInput.AdvanceFrame();
        router.Update(0.46);

        Assert.Equal("abcd", textBox.Text);

        textInput.Release();
        router.Update(1.0);

        Assert.Equal("abcd", textBox.Text);
    }

    [Fact]
    public void MouseDrag_SelectsTextAndBackspaceDeletesSelection()
    {
        var root = new UiRoot();
        var textBox = new UiTextBox("abc");

        root.AddChild(textBox);
        root.Arrange(new UiRect(0, 0, 300, 60));

        var pointer = new EmptyPointerInput
        {
            Position = new Vector2(1, 20),
            LeftDown = true,
            LeftPressed = true
        };

        var textInput = new TestTextInput();
        var focus = new UiFocusManager();

        var router = new UiInputRouter(
            root,
            pointer,
            textInput,
            focus);

        router.Update();

        pointer.LeftPressed = false;
        pointer.Position = new Vector2(50, 20);

        router.Update(1.0 / 60.0);

        Assert.True(textBox.HasSelection);
        Assert.Equal(0, textBox.SelectionStartIndex);
        Assert.Equal(3, textBox.SelectionLength);

        pointer.LeftDown = false;
        pointer.LeftReleased = true;

        router.Update();

        textInput.Press(TextInputKey.Backspace);
        router.Update();

        Assert.Equal(string.Empty, textBox.Text);
        Assert.False(textBox.HasSelection);
    }

    [Fact]
    public void Backspace_RemovesTextElementBeforeCursor()
    {
        var root =
            new UiRoot();

        var textBox =
            new UiTextBox("abc");

        root.AddChild(
            textBox);

        var pointer =
            new EmptyPointerInput();

        var textInput =
            new TestTextInput();

        var focus =
            new UiFocusManager();

        var router =
            new UiInputRouter(
                root,
                pointer,
                textInput,
                focus);

        focus.SetFocus(
            textBox);

        textInput.Press(
            TextInputKey.Left);

        router.Update();

        textInput.Release();

        textInput.Press(
            TextInputKey.Backspace);

        router.Update();

        Assert.Equal(
            "ac",
            textBox.Text);

        Assert.Equal(
            1,
            textBox.CursorIndex);
    }

    [Fact]
    public void Backspace_DoesNotSplitCombiningCharacter()
    {
        const string text =
            "a\u0301b";

        var root =
            new UiRoot();

        var textBox =
            new UiTextBox(text);

        root.AddChild(
            textBox);

        var pointer =
            new EmptyPointerInput();

        var textInput =
            new TestTextInput();

        var focus =
            new UiFocusManager();

        var router =
            new UiInputRouter(
                root,
                pointer,
                textInput,
                focus);

        focus.SetFocus(
            textBox);

        textInput.Press(
            TextInputKey.Left);

        router.Update();

        textInput.Release();

        textInput.Press(
            TextInputKey.Backspace);

        router.Update();

        Assert.Equal(
            "b",
            textBox.Text);
    }

    private sealed class TestTextInput :
        ITextInput
    {
        private TextInputKey? _pressed;
        private TextInputKey? _down;
        private IReadOnlyList<char> _characters =
            Array.Empty<char>();

        public IReadOnlyList<char> Characters =>
            _characters;

        public bool IsPressed(TextInputKey key) =>
     _pressed == key;

        public bool IsDown(TextInputKey key) =>
            _down == key;

        public void Press(TextInputKey key)
        {
            _pressed = key;
            _down = key;
            _characters = Array.Empty<char>();
        }

        // Имитирует следующий кадр:
        // клавиша всё ещё удерживается, но нового нажатия нет.
        public void AdvanceFrame()
        {
            _pressed = null;
            _characters = Array.Empty<char>();
        }

        public void Release()
        {
            _pressed = null;
            _down = null;
            _characters = Array.Empty<char>();
        }

        public void SetCharacters(params char[] characters)
        {
            _pressed = null;
            _down = null;
            _characters = characters;
        }
    }

    private sealed class EmptyPointerInput :
        IPointerInput
    {
        public Vector2 RelativeDelta { get; set; }
        public Vector2 Position { get; set; }

        public float ScrollDelta { get; set; }

        public bool LeftDown { get; set; }
        public bool LeftPressed { get; set; }
        public bool LeftReleased { get; set; }

        public bool IsDown(InputMouseButton button) =>
            button == InputMouseButton.Left && LeftDown;

        public bool IsPressed(InputMouseButton button) =>
            button == InputMouseButton.Left && LeftPressed;

        public bool IsReleased(InputMouseButton button)
        {
            var released =
                button == InputMouseButton.Left &&
                LeftReleased;

            if (released)
            {
                LeftReleased = false;
            }

            return released;
        }
    }
}