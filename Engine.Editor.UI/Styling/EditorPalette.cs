using Engine.Graphics.Commands;
using Engine.Graphics.Fonts;
using Engine.UI.Styling;

namespace Engine.Editor.UI.Styling;

public static class EditorPalette
{
    public static readonly UiColor Background =
        new(24, 27, 32, 255);

    public static readonly UiColor Panel =
        new(32, 36, 43, 255);

    public static readonly UiColor Toolbar =
        new(38, 43, 51, 255);

    public static readonly UiColor Border =
        new(53, 59, 69, 255);

    public static readonly UiColor Accent =
        new(86, 140, 214, 255);

    public static readonly UiColor Text =
        new(225, 229, 235, 255);

    public static readonly UiColor SecondaryText =
        new(146, 156, 170, 255);

    public static readonly UiColor Selected =
    new(49, 74, 105, 255);

    public static readonly UiColor Hovered =
        new(54, 62, 75, 255);

    public static readonly UiColor SelectedHovered =
        new(61, 88, 122, 255);

    public static readonly UiColor TreeRow =
    new(40, 45, 53, 255);

    public static readonly UiColor Icon =
    new(213, 219, 229, 255);

    public static UiTheme CreateTheme(FontHandle font)
    {
        return new UiTheme
        {
            DefaultFont = font,

            PanelBackground = Panel,

            TooltipBackground = Toolbar,
            TooltipBorder = Border,
            TooltipText = Text,
            TooltipFontSize = 13.0f,
            TooltipShowDelay = 0.5,

            ButtonNormal = new(43, 49, 59, 255),
            ButtonHovered = new(54, 62, 75, 255),
            ButtonPressed = new(49, 74, 105, 255),
            ButtonDisabled = new(35, 39, 46, 180),

            ButtonFocusedBorder = Accent,

            Text = Text
        };
    }
}