namespace Engine.Input;

[Flags]
public enum InputDeviceCategory
{
    None = 0,

    Keyboard = 1 << 0,
    Mouse = 1 << 1,
    Gamepad = 1 << 2,
    Touch = 1 << 3,

    Other = 1 << 4,

    All = Keyboard | Mouse | Gamepad | Touch | Other
}