using Engine.Core.Math;
using Engine.Core.Time;
using Engine.Graphics.Commands;
using Engine.Graphics.Resources;
using Engine.Input;
using Engine.Runtime;

namespace Game.Browser.Integration;

public sealed class BrowserIntegrationGame : EngineGame
{
    private const float ObjectSize = 128.0f;
    private const float MovementSpeed = 320.0f;
    private const float MaxFrameDelta = 0.1f;

    private static readonly InputAction MoveUp = new("MoveUp");
    private static readonly InputAction MoveDown = new("MoveDown");
    private static readonly InputAction MoveLeft = new("MoveLeft");
    private static readonly InputAction MoveRight = new("MoveRight");

    private TextureHandle _texture;
    private Vector2 _position;
    private float _objectSize = ObjectSize;
    public BrowserIntegrationGame(EngineRuntime runtime)
        : base(runtime)
    {
    }

    protected override void ConfigureRuntime()
    {
        BindMovement(MoveUp, "W", "Up");
        BindMovement(MoveDown, "S", "Down");
        BindMovement(MoveLeft, "A", "Left");
        BindMovement(MoveRight, "D", "Right");
    }

    private void BindMovement(
        InputAction action,
        params string[] keys)
    {
        foreach (var key in keys)
        {
            InputActions.Bind(
                action,
                new InputBinding($"Keyboard.{key}"));
        }
    }

    protected override void OnInitialize()
    {
        _position = Vector2.Zero;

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
        var deltaSeconds = (float)System.Math.Clamp(
            time.Delta.TotalSeconds,
            0.0,
            MaxFrameDelta);

        if (deltaSeconds <= 0.0f)
        {
            return;
        }

        var input = Runtime.Services.Input;

        var horizontal =
            input.GetValue(MoveRight) -
            input.GetValue(MoveLeft);

        var vertical =
            input.GetValue(MoveUp) -
            input.GetValue(MoveDown);

        var movement = new Vector2(
            horizontal,
            vertical);

        if (movement.TryNormalize(out var direction))
        {
            _position += direction * MovementSpeed * deltaSeconds;
        }

        var pointer = Runtime.Services.PointerInput;

        if (pointer is not null)
        {
            var camera = Runtime.Services.Camera;

            if (pointer.IsPressed(InputMouseButton.Left))
            {
                _position = camera.ScreenToWorld(pointer.Position);
            }
            else if (pointer.IsDown(InputMouseButton.Left))
            {
                _position += new Vector2(
                    pointer.RelativeDelta.X / camera.Zoom,
                    -pointer.RelativeDelta.Y / camera.Zoom);
            }

            if (pointer.ScrollDelta != 0.0f)
            {
                _objectSize = System.Math.Clamp(
                    _objectSize + pointer.ScrollDelta * 16.0f,
                    64.0f,
                    192.0f);
            }
        }

        ClampPositionToCamera();
    }

    private void ClampPositionToCamera()
    {
        var bounds = Runtime.Services.Camera.WorldBounds;
        var halfSize = _objectSize * 0.5f;

        _position = new Vector2(
            ClampAxis(
                _position.X,
                bounds.X + halfSize,
                bounds.X + bounds.Width - halfSize,
                bounds.X + bounds.Width * 0.5f),

            ClampAxis(
                _position.Y,
                bounds.Y + halfSize,
                bounds.Y + bounds.Height - halfSize,
                bounds.Y + bounds.Height * 0.5f));
    }

    private static float ClampAxis(
        float value,
        float minimum,
        float maximum,
        float center)
    {
        return minimum > maximum
            ? center
            : System.Math.Clamp(value, minimum, maximum);
    }

    protected override void OnRender(double interpolationAlpha)
    {
        var halfSize = _objectSize * 0.5f;

        Runtime.Services.Graphics.Submit(
            new DrawWorldTextureData(
                _texture,
                new Vector2(
                    _position.X - halfSize,
                    _position.Y - halfSize),
                new Vector2(_objectSize, _objectSize),
                new Rectangle(0.0f, 0.0f, 1.0f, 1.0f)));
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