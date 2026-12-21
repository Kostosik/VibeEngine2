using Engine.Audio;
using Engine.Camera;
using Engine.Content;
using Engine.Graphics;
using Engine.Input;

namespace Engine.Runtime;

public sealed class EngineRuntimeServices
{
    public EngineRuntimeServices(
        IGraphicsDevice graphics,
        Camera2D camera,
        InputActionMap? inputActions = null)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(camera);

        _graphics = graphics;
        _camera = camera;
        _inputActions = inputActions ?? new InputActionMap();
    }


    public EngineRuntimeServices(
        IGraphicsDevice graphics,
        IInput input,
        Camera2D camera,
        InputActionMap? inputActions = null,
        IPointerInput? pointerInput = null)
        : this(graphics, input, camera, inputActions, pointerInput, null)
    {
    }

    public EngineRuntimeServices(
        IGraphicsDevice graphics,
        IInput input,
        Camera2D camera,
        InputActionMap? inputActions,
        IPointerInput? pointerInput,
        ITextInput? textInput)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(camera);

        _graphics = graphics;
        _input = input;
        _camera = camera;
        _inputActions = inputActions ?? new InputActionMap();
        _pointerInput = pointerInput;
        _textInput = textInput;
    }


    public EngineRuntimeServices(
        IGraphicsDevice graphics,
        IInput input,
        Camera2D camera,
        IAudioManager audio,
        IContentManager content,
        InputActionMap? inputActions = null, IPointerInput? pointerInput = null)
        : this(graphics, input, camera, audio, content, inputActions, pointerInput, null)
    {
    }

    public EngineRuntimeServices(
        IGraphicsDevice graphics,
        IInput input,
        Camera2D camera,
        IAudioManager audio,
        IContentManager content,
        InputActionMap? inputActions,
        IPointerInput? pointerInput,
        ITextInput? textInput)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(audio);
        ArgumentNullException.ThrowIfNull(content);

        _graphics = graphics;
        _input = input;
        _camera = camera;
        _audio = audio;
        _content = content;
        _inputActions = inputActions ?? new InputActionMap();
        _pointerInput = pointerInput;
        _textInput = textInput;
    }

    public EngineRuntimeServices(
        IContentManager content,
        InputActionMap? inputActions = null)
    {
        ArgumentNullException.ThrowIfNull(content);

        _content = content;
        _inputActions = inputActions ?? new InputActionMap();
    }

    public IPointerInput? PointerInput => _pointerInput;

    public bool HasPointerInput => _pointerInput is not null;

    public ITextInput? TextInput => _textInput;

    public bool HasTextInput => _textInput is not null;

    public IGraphicsDevice Graphics =>
        _graphics
        ?? throw new InvalidOperationException(
            "Graphics service is not configured.");

    public IInput Input =>
        _input
        ?? throw new InvalidOperationException(
            "Input service is not configured.");

    public Camera2D Camera =>
        _camera
        ?? throw new InvalidOperationException(
            "Camera service is not configured.");

    public IAudioManager Audio =>
        _audio
        ?? throw new InvalidOperationException(
            "Audio service is not configured.");

    public IContentManager Content =>
        _content
        ?? throw new InvalidOperationException(
            "Content service is not configured.");

    public InputActionMap InputActions =>
        _inputActions
        ?? throw new InvalidOperationException(
            "Input action map is not configured.");

    private readonly IGraphicsDevice? _graphics;
    private readonly IInput? _input;
    private readonly Camera2D? _camera;
    private readonly IAudioManager? _audio;
    private readonly IContentManager? _content;
    private readonly InputActionMap? _inputActions;
    private readonly IPointerInput? _pointerInput;
    private readonly ITextInput? _textInput;
    public bool HasGraphics => _graphics is not null;

    public bool HasInput => _input is not null;

    public bool HasCamera => _camera is not null;

    public bool HasAudio => _audio is not null;

    public bool HasContent => _content is not null;

    public bool HasRenderingServices =>
        HasGraphics && HasContent && HasCamera;

    public EngineRuntimeServices()
    {
        _inputActions = new InputActionMap();
    }
}