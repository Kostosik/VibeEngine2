namespace Engine.Input;

/// <summary>
/// Supports separate updates of physical input
/// and evaluated input actions.
/// </summary>
public interface IPhasedInput : IInput
{
    void UpdateBackend();

    void UpdateActions(
        InputDeviceCategory consumedDevices =
            InputDeviceCategory.None);
}