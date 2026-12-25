using Engine.Core.Math;
using Engine.Core.Time;
using Engine.Graphics.Commands;
using Engine.Graphics.Fonts;
using Engine.Graphics.Resources;
using Engine.Input;
using Engine.Networking.Connections;
using Engine.Networking.Packets;
using Engine.Networking.Sessions;
using Engine.Networking.Transport;
using Engine.Runtime;
using Engine.UI.Controls;
using Engine.UI.Core;
using Engine.UI.Styling;
using Engine.Core.Application;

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
    private static readonly InputAction MoveObject =
    new("MoveObject");

    private static readonly InputAction ResizeObject =
        new("ResizeObject");
    private readonly ReadOnlyMemory<byte> _fontData;

    private FontHandle _font;
    private static readonly TextInputKey[] TextKeys =
        Enum.GetValues<TextInputKey>();

    private readonly HashSet<TextInputKey> _heldTextKeys = new();

    private TextureHandle _texture;
    private Vector2 _position;
    private float _objectSize = ObjectSize;

    private const string WebSocketServerUrl =
    "ws://127.0.0.1:8080/network";

    private static readonly PacketId ProbePacketId =
        new(100);

    private static readonly byte[] ProbePayload =
    {
    0x56, 0x45, 0x32, 0x01
};

    private NetworkSession? _networkSession;

    public string NetworkStatus { get; private set; } =
        "Not started";
    public BrowserIntegrationGame(
        EngineRuntime runtime,
        ReadOnlyMemory<byte> fontData = default)
        : base(runtime)
    {
        _fontData = fontData;
    }

    protected override void ConfigureRuntime()
    {
        BindMovement(MoveUp, "W", "Up");
        BindMovement(MoveDown, "S", "Down");
        BindMovement(MoveLeft, "A", "Left");
        BindMovement(MoveRight, "D", "Right");
        InputActions.Bind(
    MoveObject,
    new InputBinding("Mouse.Left"));

        InputActions.Bind(
            ResizeObject,
            new InputBinding("Mouse.Scroll"));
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
    protected override IUiRuntime? CreateUi()
    {
        if (_fontData.IsEmpty)
        {
            return null;
        }

        var services = Runtime.Services;

        _font = services.Graphics.Fonts.Create(
            _fontData,
            new FontDescription(32));

        if (!_font.IsValid)
        {
            return null;
        }

        var viewport = services.Camera.ViewportSize;

        return new UiSystem(
            services.Graphics,
            (int)viewport.X,
            (int)viewport.Y,
            pointer: services.PointerInput,
            textInput: services.TextInput,
            theme: new UiTheme
            {
                DefaultFont = _font
            });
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
        if (Ui is UiSystem ui)
        {
            InitializeUi(ui);
        }
        var transport = new WebSocketTransport();

        _networkSession = new NetworkSession(
            transport);

        _networkSession.ConnectionConnected +=
            OnNetworkConnected;

        _networkSession.ConnectionFailed +=
            OnNetworkConnectionFailed;

        _networkSession.PacketReceived +=
            OnNetworkPacketReceived;

        _networkSession.Start();

        NetworkStatus = "Connecting...";

        _networkSession.Connect(
            new NetworkEndpoint(
                new Uri(WebSocketServerUrl)));
    }

    private void OnNetworkConnected(
    NetworkConnection connection)
    {
        var packet = new NetworkPacket(
            ProbePacketId,
            NetworkChannel.Reliable,
            ProbePayload);

        NetworkStatus =
            _networkSession!.Send(
                connection.Id,
                packet)
                    ? "Connected; probe sent"
                    : "Connected; send failed";
    }

    private void InitializeUi(UiSystem ui)
    {
        var label = new UiLabel("Проверка Engine.UI — WebGL")
        {
            FontSize = 24.0f
        };

        ui.Root.AddChild(label);
        ui.Root.SetPosition(
            label,
            new Vector2(20.0f, 20.0f));

        var button = new UiButton("Нажми меня")
        {
            Width = 240.0f,
            Height = 48.0f,
            FontSize = 20.0f,
            Icon = _texture,
            IconSize = new Vector2(20.0f, 20.0f)
        };

        var clickCount = 0;

        button.Clicked += () =>
        {
            clickCount++;
            label.Text = $"Нажатий: {clickCount}";
        };

        ui.Root.AddChild(button);
        ui.Root.SetPosition(
            button,
            new Vector2(20.0f, 65.0f));

        var rotatedButton = new UiButton("Rotation / Clipping")
        {
            Width = 160.0f,
            Height = 48.0f,
            FontSize = 20.0f,
            RotationDegrees = 12.0f
        };

        ui.Root.AddChild(rotatedButton);
        ui.Root.SetPosition(
            rotatedButton,
            new Vector2(40.0f, 145.0f));

        var textBox = new UiTextBox()
        {
            Width = 320.0f,
            Height = 42.0f,
            FontSize = 20.0f,
            Placeholder = "Введите сообщение...",
            MaxLength = 128
        };

        ui.Root.AddChild(textBox);

        ui.Root.SetPosition(
            textBox,
            new Vector2(20.0f, 225.0f));

        var submittedLabel = new UiLabel("Отправлено: —")
        {
            FontSize = 20.0f
        };

        ui.Root.AddChild(submittedLabel);

        ui.Root.SetPosition(
            submittedLabel,
            new Vector2(20.0f, 280.0f));

        textBox.Submitted += text =>
        {
            submittedLabel.Text = $"Отправлено: {text}";
        };
    }

    private void OnNetworkConnectionFailed(
        NetworkConnection connection,
        NetworkConnectionFailureReason reason)
    {
        NetworkStatus =
            $"Connection failed: {reason}";
    }

    private void OnNetworkPacketReceived(
        ConnectionId connection,
        NetworkPacket packet)
    {
        if (packet.Id != ProbePacketId)
        {
            return;
        }

        NetworkStatus =
            packet.Channel == NetworkChannel.Reliable &&
            packet.Payload.Span.SequenceEqual(ProbePayload)
                ? "PASS: WebSocket echo received"
                : "FAIL: invalid echo response";
    }

    protected override void OnUpdate(TimeSnapshot time)
    {
        _networkSession?.Update();

        ProbeTextInput();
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

            if (input.IsPressed(MoveObject))
            {
                _position = camera.ScreenToWorld(
                    pointer.Position);
            }
            else if (input.IsDown(MoveObject))
            {
                _position += new Vector2(
                    pointer.RelativeDelta.X / camera.Zoom,
                    -pointer.RelativeDelta.Y / camera.Zoom);
            }

            var scroll = input.GetValue(ResizeObject);

            if (scroll != 0.0f)
            {
                _objectSize = System.Math.Clamp(
                    _objectSize + scroll * 16.0f,
                    64.0f,
                    192.0f);
            }
        }

        ClampPositionToCamera();
    }

    private void ProbeTextInput()
    {
        var textInput = Runtime.Services.TextInput;

        if (textInput is null)
        {
            return;
        }

        if (textInput.Characters.Count > 0)
        {
            Console.WriteLine(
                $"Text input: {new string(textInput.Characters.ToArray())}");
        }

        foreach (var key in TextKeys)
        {
            var isDown = textInput.IsDown(key);

            if (textInput.IsPressed(key))
            {
                Console.WriteLine($"Text key pressed: {key}");
            }

            if (isDown && _heldTextKeys.Add(key))
            {
                Console.WriteLine($"Text key down: {key}");
            }
            else if (!isDown && _heldTextKeys.Remove(key))
            {
                Console.WriteLine($"Text key up: {key}");
            }
        }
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
        var errors = new List<Exception>();

        var networkSession = _networkSession;
        _networkSession = null;

        try
        {
            networkSession?.Dispose();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }

        var font = _font;
        _font = FontHandle.Invalid;

        if (font.IsValid)
        {
            try
            {
                Runtime.Services.Graphics.Fonts.Destroy(font);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        var texture = _texture;
        _texture = TextureHandle.Invalid;

        if (texture.IsValid)
        {
            try
            {
                Runtime.Services.Graphics.Textures.Destroy(texture);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "Browser integration game shutdown failed.",
                errors);
        }
    }
}