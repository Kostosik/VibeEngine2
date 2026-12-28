using Engine.Input;

namespace Game.Sandbox.Multiplayer.Client;

public sealed class MultiplayerInputActions
{
    public InputActionMap ActionMap { get; } = new();

    public InputAction MoveUp { get; } =
        new("Multiplayer.MoveUp");

    public InputAction MoveDown { get; } =
        new("Multiplayer.MoveDown");

    public InputAction MoveLeft { get; } =
        new("Multiplayer.MoveLeft");

    public InputAction MoveRight { get; } =
        new("Multiplayer.MoveRight");

    public MultiplayerInputActions()
    {
        Bind(MoveUp, "Keyboard.W");
        Bind(MoveDown, "Keyboard.S");
        Bind(MoveLeft, "Keyboard.A");
        Bind(MoveRight, "Keyboard.D");
    }

    private void Bind(
        InputAction action,
        string path)
    {
        ActionMap.Bind(
            action,
            new InputBinding(path));
    }

    public (int X, int Y) ReadMovement(IInput input)
    {
        var x =
            (input.IsDown(MoveRight) ? 1 : 0) -
            (input.IsDown(MoveLeft) ? 1 : 0);

        var y =
            (input.IsDown(MoveDown) ? 1 : 0) -
            (input.IsDown(MoveUp) ? 1 : 0);

        return (x, y);
    }
}