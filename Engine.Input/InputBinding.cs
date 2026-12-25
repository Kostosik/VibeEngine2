namespace Engine.Input;

public readonly record struct InputBinding(string Path)
{
    public bool IsValid =>
        !string.IsNullOrWhiteSpace(Path);

    public bool IsTransient =>
    string.Equals(
        Path,
        "Mouse.Scroll",
        StringComparison.OrdinalIgnoreCase);

    public InputDeviceCategory DeviceCategory
    {
        get
        {
            if (!IsValid)
            {
                return InputDeviceCategory.None;
            }

            if (Path.StartsWith(
                    "Keyboard.",
                    StringComparison.OrdinalIgnoreCase))
            {
                return InputDeviceCategory.Keyboard;
            }

            if (Path.StartsWith(
                    "Mouse.",
                    StringComparison.OrdinalIgnoreCase))
            {
                return InputDeviceCategory.Mouse;
            }

            if (Path.StartsWith(
                    "Gamepad.",
                    StringComparison.OrdinalIgnoreCase))
            {
                return InputDeviceCategory.Gamepad;
            }

            if (Path.StartsWith(
                    "Touch.",
                    StringComparison.OrdinalIgnoreCase))
            {
                return InputDeviceCategory.Touch;
            }

            return InputDeviceCategory.Other;
        }
    }
    public override string ToString()
    {
        return Path;
    }
}