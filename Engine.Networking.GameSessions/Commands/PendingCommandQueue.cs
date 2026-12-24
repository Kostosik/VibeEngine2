using Engine.Core.Commands;
using Engine.Core.Time;
using Engine.Networking.GameSessions.Participants;

namespace Engine.Networking.GameSessions.Commands;

internal sealed class PendingCommandQueue
{
    internal readonly record struct Entry(
        CommandContext Context,
        ICommand Command);

    private sealed class TickSlot
    {
        public Tick Tick;

        public List<Entry> Commands { get; } = new();

        public Dictionary<ParticipantId, int> ParticipantCounts
        {
            get;
        } = new();
    }

    private readonly ServerCommandIngressOptions _options;

    private readonly TickSlot[] _slots;

    private readonly Dictionary<ParticipantId, int>
        _participantCounts = new();

    private bool _processing;

    public PendingCommandQueue(
        ServerCommandIngressOptions options,
        Tick initialTick)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.Validate();

        _options = options;

        _slots = new TickSlot[options.MaxFutureTicks + 1];

        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i] = new TickSlot();
        }

        NextTick = initialTick;
    }

    public Tick NextTick { get; private set; }

    public int Count { get; private set; }

    public int GetPendingCount(ParticipantId participant)
    {
        return _participantCounts.GetValueOrDefault(participant);
    }

    public CommandSubmissionResult TryEnqueue(
        in CommandContext context,
        IReadOnlyList<ICommand> commands)
    {
        if (_processing)
        {
            throw new InvalidOperationException(
                "Cannot enqueue commands during tick processing.");
        }
        if (!context.ParticipantId.IsValid ||
            commands is null ||
            commands.Count == 0)
        {
            return CommandSubmissionResult.InvalidEnvelope;
        }

        if (commands.Count > _options.MaxCommandsPerBatch)
        {
            return CommandSubmissionResult.BatchLimitExceeded;
        }

        if (context.TargetTick.Value < NextTick.Value)
        {
            return CommandSubmissionResult.TickTooOld;
        }

        if (context.TargetTick.Value - NextTick.Value >
            (ulong)_options.MaxFutureTicks)
        {
            return CommandSubmissionResult.TickTooFarAhead;
        }

        var count = commands.Count;

        var participant = context.ParticipantId;

        var participantPending =
            _participantCounts.GetValueOrDefault(participant);

        if (count >
            _options.MaxPendingCommandsPerParticipant -
            participantPending)
        {
            return CommandSubmissionResult.ParticipantQueueFull;
        }

        if (count > _options.MaxPendingCommands - Count)
        {
            return CommandSubmissionResult.SessionQueueFull;
        }

        var slot = GetSlot(context.TargetTick);

        if (slot.Commands.Count != 0 &&
            slot.Tick != context.TargetTick)
        {
            throw new InvalidOperationException(
                "Pending command tick slot collision.");
        }

        var participantTickCount =
            slot.ParticipantCounts.GetValueOrDefault(participant);

        if (count >
            _options.MaxCommandsPerParticipantPerTick -
            participantTickCount)
        {
            return CommandSubmissionResult
                .ParticipantTickLimitExceeded;
        }

        if (count >
            _options.MaxCommandsPerTick - slot.Commands.Count)
        {
            return CommandSubmissionResult.SessionTickLimitExceeded;
        }

        for (var i = 0; i < count; i++)
        {
            if (commands[i] is null)
            {
                return CommandSubmissionResult.InvalidEnvelope;
            }
        }

        slot.Commands.EnsureCapacity(
            slot.Commands.Count + count);

        slot.Tick = context.TargetTick;

        for (var i = 0; i < count; i++)
        {
            slot.Commands.Add(
                new Entry(context, commands[i]));
        }

        slot.ParticipantCounts[participant] =
            participantTickCount + count;

        _participantCounts[participant] =
            participantPending + count;

        Count += count;

        return CommandSubmissionResult.Accepted;
    }

    public void ProcessTick(
        Tick tick,
        Action<CommandContext, ICommand> submit)
    {
        ArgumentNullException.ThrowIfNull(submit);

        if (_processing)
        {
            throw new InvalidOperationException(
                "Pending command processing is not reentrant.");
        }

        if (tick != NextTick)
        {
            throw new InvalidOperationException(
                $"Expected tick {NextTick.Value}, " +
                $"received {tick.Value}.");
        }

        var nextTick = new Tick(
            checked(tick.Value + 1));

        var slot = GetSlot(tick);

        if (slot.Commands.Count != 0 &&
            slot.Tick != tick)
        {
            throw new InvalidOperationException(
                "Pending command tick slot collision.");
        }

        _processing = true;

        // Close the current tick before invoking callbacks.
        NextTick = nextTick;

        try
        {
            foreach (var entry in slot.Commands)
            {
                submit(entry.Context, entry.Command);
            }
        }
        finally
        {
            ReleaseSlot(slot);

            _processing = false;
        }
    }

    public int RemoveParticipant(ParticipantId participant)
    {
        if (_processing)
        {
            throw new InvalidOperationException(
                "Cannot remove commands during tick processing.");
        }

        if (!_participantCounts.TryGetValue(
                participant,
                out var pendingCount))
        {
            return 0;
        }

        foreach (var slot in _slots)
        {
            if (!slot.ParticipantCounts.Remove(
                    participant,
                    out _))
            {
                continue;
            }

            var commands = slot.Commands;
            var writeIndex = 0;

            for (var readIndex = 0;
                 readIndex < commands.Count;
                 readIndex++)
            {
                var entry = commands[readIndex];

                if (entry.Context.ParticipantId == participant)
                {
                    continue;
                }

                if (writeIndex != readIndex)
                {
                    commands[writeIndex] = entry;
                }

                writeIndex++;
            }

            commands.RemoveRange(
                writeIndex,
                commands.Count - writeIndex);

            if (commands.Count == 0)
            {
                slot.Tick = default;
            }
        }

        _participantCounts.Remove(participant);

        Count -= pendingCount;

        return pendingCount;
    }

    public void Clear()
    {
        if (_processing)
        {
            throw new InvalidOperationException(
                "Cannot clear commands during tick processing.");
        }

        foreach (var slot in _slots)
        {
            slot.Commands.Clear();

            slot.ParticipantCounts.Clear();

            slot.Tick = default;
        }

        _participantCounts.Clear();

        Count = 0;
    }

    private TickSlot GetSlot(Tick tick)
    {
        var index = (int)(
            tick.Value % (ulong)_slots.Length);

        return _slots[index];
    }

    private void ReleaseSlot(TickSlot slot)
    {
        foreach (var pair in slot.ParticipantCounts)
        {
            var remaining =
                _participantCounts[pair.Key] - pair.Value;

            if (remaining == 0)
            {
                _participantCounts.Remove(pair.Key);
            }
            else
            {
                _participantCounts[pair.Key] = remaining;
            }
        }

        Count -= slot.Commands.Count;

        slot.Commands.Clear();

        slot.ParticipantCounts.Clear();

        slot.Tick = default;
    }
}