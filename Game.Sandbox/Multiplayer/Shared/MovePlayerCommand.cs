using Engine.Core.Commands;

namespace Game.Sandbox.Multiplayer.Shared;

public sealed record MovePlayerCommand(
    ulong NetworkEntityId,
    int X,
    int Y) : ICommand;