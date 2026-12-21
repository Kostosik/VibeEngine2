using Engine.Graphics.Commands;

namespace Engine.Editor.UI.Styling;

internal static class EditorPalette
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
}