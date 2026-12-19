namespace Engine.Networking.Protocol;

public readonly record struct NetworkClientId(
    ulong Value)
{
    public bool IsValid =>
        Value != 0;

    public static NetworkClientId Invalid =>
        default;
}
