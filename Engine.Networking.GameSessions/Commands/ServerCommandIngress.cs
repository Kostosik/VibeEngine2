using Engine.Core.Commands;
using Engine.Core.Time;
using Engine.Networking.Connections;
using Engine.Networking.GameSessions.Integration;
using Engine.Networking.GameSessions.Participants;
using Engine.Networking.GameSessions.Sessions;
using Engine.Networking.Simulation;

namespace Engine.Networking.GameSessions.Commands;

/// <summary>
/// Accepts and schedules authoritative game commands.
/// All operations must run on the owning application thread.
/// </summary>
public sealed class ServerCommandIngress : IDisposable
{
    private readonly record struct SequenceState(
        ulong BindingVersion,
        ulong LastSequence);
    private readonly record struct AuthorizationState(CommandContext Context,ulong StateRestoreVersion);
    private readonly CommandGuard<AuthorizationState> _commandGuard;
    private readonly GameSession _gameSession;

    private readonly PeerMembershipAdapter _membership;

    private readonly CommandQueue _commandQueue;

    private readonly CommandAuthorizationPolicy _authorize;

    private readonly PendingCommandQueue _pending;

    private readonly Dictionary<ParticipantId, SequenceState>
        _sequences = new();
    private ulong _observedStateRestoreVersion;
    private readonly Action<CommandContext, ICommand>
        _submitCommand;

    private bool _disposed;

    public ServerCommandIngress(
        GameSession gameSession,
        PeerMembershipAdapter membership,
        CommandQueue commandQueue,
        CommandAuthorizationPolicy authorize,
        Tick initialTick,
        ServerCommandIngressOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(gameSession);
        ArgumentNullException.ThrowIfNull(membership);
        ArgumentNullException.ThrowIfNull(commandQueue);
        ArgumentNullException.ThrowIfNull(authorize);

        ObjectDisposedException.ThrowIf(
            gameSession.IsDisposed,
            gameSession);

        _gameSession = gameSession;
        _membership = membership;
        _commandQueue = commandQueue;
        _authorize = authorize;
        _commandGuard =
            new CommandGuard<AuthorizationState>(
                EvaluateAuthorization);
        _pending = new PendingCommandQueue(
            options ?? new ServerCommandIngressOptions(),
            initialTick);

        _submitCommand = SubmitGuardedCommand;
        _observedStateRestoreVersion = _gameSession.StateRestoreVersion;

        _gameSession.ParticipantInvalidated +=
            OnParticipantInvalidated;
    }

    public Tick NextTick =>
        _pending.NextTick;

    public int PendingCommandCount =>
        _pending.Count;

    public int GetPendingCommandCount(
        ParticipantId participant)
    {
        ThrowIfDisposed();

        return _pending.GetPendingCount(participant);
    }

    public CommandSubmissionResult SubmitLocal(
        ParticipantId participantId,
        NetworkCommandEnvelope envelope)
    {
        ThrowIfDisposed();

        if (!_gameSession.TryGetParticipant(
                participantId,
                out var participant))
        {
            return CommandSubmissionResult.ParticipantNotFound;
        }

        if (!participant.IsLocal)
        {
            return CommandSubmissionResult.InvalidParticipantKind;
        }

        if (!participant.IsActive)
        {
            return CommandSubmissionResult.ParticipantInactive;
        }

        return Submit(participant, envelope);
    }

    public CommandSubmissionResult SubmitRemote(
        ConnectionId connection,
        NetworkCommandEnvelope envelope)
    {
        ThrowIfDisposed();

        if (!_membership.TryGetParticipant(
                connection,
                out var participant))
        {
            return CommandSubmissionResult.ParticipantNotFound;
        }

        if (!participant.HasNetworkBinding)
        {
            return CommandSubmissionResult.ParticipantInactive;
        }

        if (!_gameSession.TryGetParticipant(
                participant.Id,
                out var current) ||
            !ReferenceEquals(current, participant))
        {
            return CommandSubmissionResult.ParticipantNotFound;
        }

        return Submit(participant, envelope);
    }

    public void ProcessTick(Tick tick)
    {
        ThrowIfDisposed();

        SynchronizeWorldState();

        _pending.ProcessTick(
            tick,
            _submitCommand);
    }

    private void OnParticipantInvalidated(
    ParticipantId participant)
    {
        _pending.RemoveParticipant(participant);

        _sequences.Remove(participant);
    }
    private void SynchronizeWorldState()
    {
        var currentVersion =
            _gameSession.StateRestoreVersion;

        if (_observedStateRestoreVersion == currentVersion)
        {
            return;
        }

        _pending.Clear();

        _observedStateRestoreVersion = currentVersion;
    }
    private CommandSubmissionResult Submit(
        GameSessionParticipant participant,
        NetworkCommandEnvelope envelope)
    {
        SynchronizeWorldState();
        if (envelope is null)
        {
            return CommandSubmissionResult.InvalidEnvelope;
        }

        if (envelope.Sequence == 0)
        {
            return CommandSubmissionResult.InvalidSequence;
        }

        if (_sequences.TryGetValue(
                participant.Id,
                out var sequence) &&
            sequence.BindingVersion ==
                participant.BindingVersion &&
            envelope.Sequence <= sequence.LastSequence)
        {
            return CommandSubmissionResult.DuplicateOrOutOfOrder;
        }

        var context = new CommandContext(
            participant.Id,
            participant.BindingVersion,
            envelope.Sequence,
            envelope.TargetTick);

        var result = _pending.TryEnqueue(
            context,
            envelope.Commands);

        if (result == CommandSubmissionResult.Accepted)
        {
            _sequences[participant.Id] =
                new SequenceState(
                    participant.BindingVersion,
                    envelope.Sequence);
        }

        return result;
    }

    private void SubmitGuardedCommand(
    CommandContext context,
    ICommand command)
    {
        if (!IsCurrentParticipant(context))
        {
            return;
        }

        var state = new AuthorizationState(
            context,
            _observedStateRestoreVersion);

        _commandQueue.Enqueue(
            command,
            _commandGuard,
            in state);
    }

    private bool EvaluateAuthorization(
    in AuthorizationState state,
    ICommand command)
    {
        return Authorize(
            state.Context,
            state.StateRestoreVersion,
            command);
    }

    private bool Authorize(
        in CommandContext context,
        ulong stateRestoreVersion,
        ICommand command)
    {
        if (!IsCurrentParticipant(context))
        {
            return false;
        }

        if (_gameSession.StateRestoreVersion !=
            stateRestoreVersion)
        {
            return false;
        }

        return _authorize(in context, command);
    }

    private bool IsCurrentParticipant(
        in CommandContext context)
    {
        if (_disposed || _gameSession.IsDisposed)
        {
            return false;
        }

        if (!_gameSession.TryGetParticipant(
                context.ParticipantId,
                out var participant) ||
            !participant.IsActive ||
            participant.BindingVersion !=
                context.BindingVersion)
        {
            return false;
        }

        return participant.IsLocal ||
               participant.HasNetworkBinding;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _pending.Clear();

        _disposed = true;

        _gameSession.ParticipantInvalidated -=
            OnParticipantInvalidated;

        _sequences.Clear();
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);

        ObjectDisposedException.ThrowIf(
            _gameSession.IsDisposed,
            _gameSession);
    }
}