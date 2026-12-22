using Engine.Core.Math;
using Engine.Input;
using Engine.Input.Cursors;
using Engine.UI.Core;
using Engine.UI.Input;
using Engine.UI.Layout;
using Engine.Graphics.Commands;
using Engine.Graphics.Resources;

namespace Engine.UI.Controls;

public enum UiButtonState
{
    Normal,
    Hovered,
    Pressed,
    Disabled,
    Focused
}

public sealed class UiButton : UiWidget
{
    public UiButton(
        string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        Text = text;
        Focusable = true;

        HorizontalAlignment =
            UiHorizontalAlignment.Left;

        VerticalAlignment =
            UiVerticalAlignment.Top;

        Cursor =
    CursorShape.Hand;
    }

    public UiTextHorizontalAlignment
    HorizontalTextAlignment
    { get; set; } =
        UiTextHorizontalAlignment.Center;

    public UiTextVerticalAlignment VerticalTextAlignment{ get; set; } =  UiTextVerticalAlignment.Center;

    public string Text { get; set; }
    public TextureHandle Icon { get; set; }
    public UiColor IconTint { get; set; } = UiColor.White;
    public Vector2 IconSize { get; set; } =
        new(16.0f, 16.0f);

    public float IconSpacing { get; set; } =
        4.0f;
    public UiColor? Background { get; set; }

    public UiColor? HoveredBackground { get; set; }
    public UiColor? PressedBackground { get; set; }

    private bool _rightPressed;
    public float FontSize { get; set; } = 16.0f;
    public bool IconOnly { get; set; }
    public UiThickness Padding { get; set; } =
        new(
            12.0f,
            8.0f,
            12.0f,
            8.0f);

    public UiButtonState State
    {
        get
        {
            if (!Enabled)
            {
                return UiButtonState.Disabled;
            }

            if (IsPressed)
            {
                return UiButtonState.Pressed;
            }

            if (IsFocused)
            {
                return UiButtonState.Focused;
            }

            if (IsHovered)
            {
                return UiButtonState.Hovered;
            }

            return UiButtonState.Normal;
        }
    }

    public event Action? Clicked;
    public event Action<UiPointerEvent>? RightClicked;
    public bool HandleRightClick { get; set; } = true;
    public void Click()
    {
        if (!Enabled)
        {
            return;
        }

        Clicked?.Invoke();
    }
    protected override Vector2 MeasureCore(
        UiLayoutContext context,
        Vector2 availableSize)
    {
        return new Vector2(
            Width ?? 180.0f,
            Height ?? 42.0f);
    }


    protected override void OnRender(
        UiRenderContext context)
    {
        var background =
            State switch
            {
                UiButtonState.Hovered =>
                    HoveredBackground ?? context.Theme.ButtonHovered,

                UiButtonState.Pressed =>
                    PressedBackground ?? context.Theme.ButtonPressed,

                UiButtonState.Disabled =>
                    context.Theme.ButtonDisabled,

                _ => Background ?? context.Theme.ButtonNormal
            };

        context.DrawRectangle(
            Bounds,
            background,
            filled: true);

        if (State == UiButtonState.Focused)
        {
            context.DrawRectangle(
                Bounds,
                context.Theme.ButtonFocusedBorder,
                filled: false,
                layer: 1);
        }

        var deflatedBounds =
            Bounds.Deflate(Padding);

        // На очень узких кнопках область содержимого
        // не должна иметь отрицательные размеры.
        var contentBounds = new UiRect(
            deflatedBounds.X,
            deflatedBounds.Y,
            MathF.Max(0.0f, deflatedBounds.Width),
            MathF.Max(0.0f, deflatedBounds.Height));

        context.PushClip(contentBounds);

        try
        {
            RenderContent(context, contentBounds);
        }
        finally
        {
            context.PopClip();
        }
    }

    private void RenderContent(
    UiRenderContext context,
    UiRect bounds)
    {
        if (bounds.Width <= 0.0f ||
            bounds.Height <= 0.0f)
        {
            return;
        }

        var hasIcon =
            Icon.IsValid &&
            float.IsFinite(IconSize.X) &&
            float.IsFinite(IconSize.Y) &&
            IconSize.X > 0.0f &&
            IconSize.Y > 0.0f;

        var text =
    IconOnly && hasIcon
        ? string.Empty
        : Text;

        var iconSize = Vector2.Zero;

        if (hasIcon)
        {
            var scale = MathF.Min(
                1.0f,
                MathF.Min(
                    bounds.Width / IconSize.X,
                    bounds.Height / IconSize.Y));

            iconSize = IconSize * scale;
        }

        var spacing =
            hasIcon &&
            !string.IsNullOrEmpty(Text) &&
            float.IsFinite(IconSpacing)
                ? MathF.Max(0.0f, IconSpacing)
                : 0.0f;

        var availableTextWidth = MathF.Max(
            0.0f,
            bounds.Width - iconSize.X - spacing);

        var displayedText =
            UiTextLayout.TruncateToFit(
                Text,
                availableTextWidth,
                candidate =>
                    context.MeasureText(
                        candidate,
                        FontSize).X);

        if (string.IsNullOrEmpty(displayedText))
        {
            spacing = 0.0f;
        }

        var textSize =
            context.MeasureText(
                displayedText,
                FontSize);

        var contentSize = new Vector2(
            iconSize.X + spacing + textSize.X,
            MathF.Max(iconSize.Y, textSize.Y));

        var position =
            UiTextLayout.CalculatePosition(
                bounds,
                contentSize,
                HorizontalTextAlignment,
                VerticalTextAlignment);

        if (hasIcon)
        {
            context.DrawTexture(
                Icon,
                new UiRect(
                    position.X,
                    position.Y +
                        (contentSize.Y - iconSize.Y) * 0.5f,
                    iconSize.X,
                    iconSize.Y),
                new Rectangle(
                    0.0f,
                    0.0f,
                    1.0f,
                    1.0f),
                layer: 1,
                tint: IconTint);
        }

        context.DrawText(
            displayedText,
            new Vector2(
                position.X + iconSize.X + spacing,
                position.Y +
                    (contentSize.Y - textSize.Y) * 0.5f),
            FontSize,
            context.Theme.Text);
    }

    protected override void OnPointerDown(
    UiPointerEvent pointer)
    {
        if (!Enabled)
        {
            return;
        }

        if (pointer.Button == InputMouseButton.Right)
        {
            // Если событие не подписано, позволяем
            // обработать ПКМ родительскому виджету.
            if (!HandleRightClick ||
                RightClicked is null)
            {
                return;
            }

            _rightPressed = true;
            pointer.Handled = true;
            return;
        }

        if (pointer.Button != InputMouseButton.Left)
        {
            return;
        }

        IsPressed = true;
        pointer.Handled = true;
    }

    protected override void OnPointerUp(
        UiPointerEvent pointer)
    {
        if (pointer.Button == InputMouseButton.Right)
        {
            if (!HandleRightClick ||
                !_rightPressed)
            {
                return;
            }

            _rightPressed = false;

            if (ContainsPoint(pointer.Position))
            {
                RightClicked?.Invoke(pointer);
            }

            pointer.Handled = true;
            return;
        }

        if (pointer.Button != InputMouseButton.Left ||
            !IsPressed)
        {
            return;
        }

        IsPressed = false;

        if (ContainsPoint(pointer.Position))
        {
            Click();
        }

        pointer.Handled = true;
    }

    protected override void OnSubmit()
    {
        Click();
    }
}