namespace Engine.Networking.Composition.Client;

public enum ClientCompositionState : byte
{
    Stopped = 0,

    Disconnected = 1,

    Connecting = 2,

    Synchronizing = 3,

    Ready = 4,

    Faulted = 5,

    Disposed = 6,

    Disconnecting = 7
}