
using Engine.Core.Math;
using Engine.Core.Time;
using Engine.Graphics.Commands;
using Engine.Graphics.Resources;
using Engine.Runtime;

namespace Game.Browser.Integration;

public sealed class BrowserIntegrationGame : EngineGame
{
    private const float ObjectSize = 128.0f;
    private const float MaxFrameDelta = 0.1f;

    private TextureHandle _texture;

    private Vector2 _position;
    private Vector2 _velocity;

    public BrowserIntegrationGame(EngineRuntime runtime)
        : base(runtime)
    {
    }

    protected override void OnInitialize()
    {
        _position = Vector2.Zero;
        _velocity = new Vector2(180.0f, 135.0f);

        var textureData = new TextureData(
            1,
            1,
            TextureFormat.Rgba8,
            new byte[]
            {
                0, 200, 255, 255
            });

        _texture = Runtime.Services.Graphics.Textures.Create(
            textureData);
    }

    protected override void OnUpdate(TimeSnapshot time)
    {
        var deltaSeconds = (float)Math.Clamp(
            time.Delta.TotalSeconds,
            0.0,
            MaxFrameDelta);

        if (deltaSeconds <= 0.0f)
        {
            return;
        }

        var bounds = Runtime.Services.Camera.WorldBounds;
        var halfSize = ObjectSize * 0.5f;

        var x = AdvanceAxis(
            _position.X,
            _velocity.X,
            deltaSeconds,
            bounds.X + halfSize,
            bounds.X + bounds.Width - halfSize);

        var y = AdvanceAxis(
            _position.Y,
            _velocity.Y,
            deltaSeconds,
            bounds.Y + halfSize,
            bounds.Y + bounds.Height - halfSize);

        _position = new Vector2(
            x.Position,
            y.Position);

        _velocity = new Vector2(
            x.Velocity,
            y.Velocity);
    }

    protected override void OnRender(double interpolationAlpha)
    {
        var halfSize = ObjectSize * 0.5f;

        Runtime.Services.Graphics.Submit(
            new DrawWorldTextureData(
                _texture,
                new Vector2(
                    _position.X - halfSize,
                    _position.Y - halfSize),
                new Vector2(ObjectSize, ObjectSize),
                new Rectangle(0.0f, 0.0f, 1.0f, 1.0f)));
    }

    private static (float Position, float Velocity) AdvanceAxis(
        float position,
        float velocity,
        float deltaSeconds,
        float minimum,
        float maximum)
    {
        if (minimum >= maximum)
        {
            return ((minimum + maximum) * 0.5f, velocity);
        }

        var nextPosition = position + velocity * deltaSeconds;

        while (nextPosition < minimum || nextPosition > maximum)
        {
            if (nextPosition < minimum)
            {
                nextPosition = minimum + (minimum - nextPosition);
                velocity = MathF.Abs(velocity);
            }
            else
            {
                nextPosition = maximum - (nextPosition - maximum);
                velocity = -MathF.Abs(velocity);
            }
        }

        return (nextPosition, velocity);
    }

    protected override void OnShutdown()
    {
        if (!_texture.IsValid)
        {
            return;
        }

        Runtime.Services.Graphics.Textures.Destroy(_texture);
        _texture = TextureHandle.Invalid;
    }
}
