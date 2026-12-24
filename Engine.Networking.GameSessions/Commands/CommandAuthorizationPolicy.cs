using Engine.Core.Commands;

namespace Engine.Networking.GameSessions.Commands;

/// <summary>
/// Evaluates whether a participant is allowed to execute
/// a command against the current authoritative game state.
/// </summary>
/// <remarks>
/// Invoked immediately before command execution
/// on the owning application thread.
/// The policy must not mutate game state or command queues.
/// </remarks>
public delegate bool CommandAuthorizationPolicy(
    in CommandContext context,
    ICommand command);