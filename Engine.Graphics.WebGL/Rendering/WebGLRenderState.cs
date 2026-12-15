using Engine.Graphics.Rendering;
using Engine.Graphics.WebGL.Interop;

namespace Engine.Graphics.WebGL.Rendering;

internal sealed class WebGLRenderState
{
    private readonly WebGLContextApi _api;

    private RenderState _current;
    private bool _hasCurrent;

    public WebGLRenderState(WebGLContextApi api)
    {
        ArgumentNullException.ThrowIfNull(api);
        _api = api;
    }

    public void Apply(RenderState state)
    {
        Validate(state);

        if (_hasCurrent && _current == state)
        {
            return;
        }

        var blend = state.Blend;
        var depth = state.Depth;
        var rasterizer = state.Rasterizer;
        var scissor = state.Scissor;
        var polygonOffset = rasterizer.PolygonOffset;

        _api.ApplyRenderState(
            blend.Mode != RenderBlendMode.Disabled,
            ToWebGLBlendFactor(blend.SourceColorFactor),
            ToWebGLBlendFactor(blend.DestinationColorFactor),
            ToWebGLBlendEquation(blend.ColorEquation),
            ToWebGLBlendFactor(blend.SourceAlphaFactor),
            ToWebGLBlendFactor(blend.DestinationAlphaFactor),
            ToWebGLBlendEquation(blend.AlphaEquation),
            depth.TestEnabled,
            depth.WriteEnabled,
            ToWebGLDepthFunction(depth.Function),
            rasterizer.CullMode != RenderCullMode.Disabled,
            ToWebGLCullFace(rasterizer.CullMode),
            ToWebGLFrontFace(rasterizer.FrontFace),
            polygonOffset.Enabled,
            polygonOffset.Factor,
            polygonOffset.Units,
            scissor.Enabled,
            scissor.X,
            scissor.Y,
            scissor.Width,
            scissor.Height);

        _current = state;
        _hasCurrent = true;
    }

    public void ClearBuffers(
        bool clearColor,
        bool clearDepth,
        Engine.Core.Math.Vector4 color)
    {
        if (!clearColor && !clearDepth)
        {
            return;
        }

        _api.ClearBuffers(
            clearColor,
            clearDepth,
            color.X,
            color.Y,
            color.Z,
            color.W);
    }

    public void Invalidate()
    {
        _hasCurrent = false;
    }

    private static void Validate(RenderState state)
    {
        if (!Enum.IsDefined(state.Blend.Mode) ||
            !Enum.IsDefined(state.Blend.SourceColorFactor) ||
            !Enum.IsDefined(state.Blend.DestinationColorFactor) ||
            !Enum.IsDefined(state.Blend.SourceAlphaFactor) ||
            !Enum.IsDefined(state.Blend.DestinationAlphaFactor) ||
            !Enum.IsDefined(state.Blend.ColorEquation) ||
            !Enum.IsDefined(state.Blend.AlphaEquation))
        {
            throw new ArgumentOutOfRangeException(
                nameof(state),
                "Unsupported blend state.");
        }

        if (!Enum.IsDefined(state.Depth.Function))
        {
            throw new ArgumentOutOfRangeException(
                nameof(state),
                "Unsupported depth function.");
        }

        if (!Enum.IsDefined(state.Rasterizer.CullMode) ||
            !Enum.IsDefined(state.Rasterizer.FrontFace) ||
            !Enum.IsDefined(state.Rasterizer.PolygonMode))
        {
            throw new ArgumentOutOfRangeException(
                nameof(state),
                "Unsupported rasterizer state.");
        }

        // WebGL2 does not expose desktop OpenGL polygon mode.
        if (state.Rasterizer.PolygonMode != RenderPolygonMode.Fill)
        {
            throw new NotSupportedException(
                "WebGL2 supports only filled polygon rendering.");
        }

        if (!float.IsFinite(state.Rasterizer.PolygonOffset.Factor) ||
            !float.IsFinite(state.Rasterizer.PolygonOffset.Units))
        {
            throw new ArgumentOutOfRangeException(
                nameof(state),
                "Polygon offset values must be finite.");
        }

        if (state.Scissor.Width < 0 ||
            state.Scissor.Height < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(state),
                "Scissor dimensions cannot be negative.");
        }
    }

    private static int ToWebGLBlendFactor(RenderBlendFactor factor)
    {
        return factor switch
        {
            RenderBlendFactor.Zero => 0x0000,
            RenderBlendFactor.One => 0x0001,

            RenderBlendFactor.SourceColor => 0x0300,
            RenderBlendFactor.OneMinusSourceColor => 0x0301,

            RenderBlendFactor.SourceAlpha => 0x0302,
            RenderBlendFactor.OneMinusSourceAlpha => 0x0303,

            RenderBlendFactor.DestinationAlpha => 0x0304,
            RenderBlendFactor.OneMinusDestinationAlpha => 0x0305,

            RenderBlendFactor.DestinationColor => 0x0306,
            RenderBlendFactor.OneMinusDestinationColor => 0x0307,

            RenderBlendFactor.SourceAlphaSaturate => 0x0308,

            _ => throw new ArgumentOutOfRangeException(nameof(factor))
        };
    }

    private static int ToWebGLBlendEquation(RenderBlendEquation equation)
    {
        return equation switch
        {
            RenderBlendEquation.Add => 0x8006,
            RenderBlendEquation.Minimum => 0x8007,
            RenderBlendEquation.Maximum => 0x8008,
            RenderBlendEquation.Subtract => 0x800A,
            RenderBlendEquation.ReverseSubtract => 0x800B,

            _ => throw new ArgumentOutOfRangeException(nameof(equation))
        };
    }

    private static int ToWebGLDepthFunction(RenderDepthFunction function)
    {
        return function switch
        {
            RenderDepthFunction.Never => 0x0200,
            RenderDepthFunction.Less => 0x0201,
            RenderDepthFunction.Equal => 0x0202,
            RenderDepthFunction.LessOrEqual => 0x0203,
            RenderDepthFunction.Greater => 0x0204,
            RenderDepthFunction.NotEqual => 0x0205,
            RenderDepthFunction.GreaterOrEqual => 0x0206,
            RenderDepthFunction.Always => 0x0207,

            _ => throw new ArgumentOutOfRangeException(nameof(function))
        };
    }

    private static int ToWebGLCullFace(RenderCullMode mode)
    {
        return mode switch
        {
            RenderCullMode.Front => 0x0404,
            RenderCullMode.Back => 0x0405,
            RenderCullMode.Disabled => 0x0405,

            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }

    private static int ToWebGLFrontFace(RenderFrontFace face)
    {
        return face switch
        {
            RenderFrontFace.Clockwise => 0x0900,
            RenderFrontFace.CounterClockwise => 0x0901,

            _ => throw new ArgumentOutOfRangeException(nameof(face))
        };
    }
}