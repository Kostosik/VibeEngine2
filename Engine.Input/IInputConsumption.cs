namespace Engine.Input;

/// <summary>
/// Provides input device categories consumed
/// by a higher-priority input consumer.
/// </summary>
public interface IInputConsumption
{
    InputDeviceCategory ConsumedDevices { get; }
}