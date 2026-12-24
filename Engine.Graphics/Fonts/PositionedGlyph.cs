using Engine.Core.Math;
using Engine.Graphics.Resources;

namespace Engine.Graphics.Fonts;

public readonly record struct PositionedGlyph(
    TextureHandle Texture,
    Rectangle Bounds,
    Rectangle UV);