using Engine.Graphics.Resources;

namespace Engine.Graphics3D.Models;

public sealed class ModelSamplerData
{
    public TextureFilter? MinificationFilter { get; }

    public TextureFilter? MagnificationFilter { get; }

    public TextureWrapMode WrapS { get; }

    public TextureWrapMode WrapT { get; }

    public static ModelSamplerData Default { get; } = new();

    public ModelSamplerData(
        TextureFilter? minificationFilter = null,
        TextureFilter? magnificationFilter = null,
        TextureWrapMode wrapS = TextureWrapMode.Repeat,
        TextureWrapMode wrapT = TextureWrapMode.Repeat)
    {
        if (minificationFilter is { } min &&
            !Enum.IsDefined(min))
        {
            throw new ArgumentOutOfRangeException(
                nameof(minificationFilter));
        }

        if (magnificationFilter is { } mag &&
            mag is not TextureFilter.Nearest and
                  not TextureFilter.Linear)
        {
            throw new ArgumentOutOfRangeException(
                nameof(magnificationFilter));
        }

        if (!Enum.IsDefined(wrapS))
        {
            throw new ArgumentOutOfRangeException(nameof(wrapS));
        }

        if (!Enum.IsDefined(wrapT))
        {
            throw new ArgumentOutOfRangeException(nameof(wrapT));
        }

        MinificationFilter = minificationFilter;
        MagnificationFilter = magnificationFilter;
        WrapS = wrapS;
        WrapT = wrapT;
    }
}