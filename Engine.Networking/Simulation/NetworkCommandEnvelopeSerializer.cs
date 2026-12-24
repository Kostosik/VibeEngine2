using Engine.Core.Commands;
using Engine.Core.Replays;
using Engine.Core.Time;
using System.Text.Json;

namespace Engine.Networking.Simulation;

public static class NetworkCommandEnvelopeSerializer
{
    public static byte[] Serialize(
        NetworkCommandEnvelope envelope,
        ReplayCommandRegistry registry,
        NetworkCommandLimits limits)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(limits);

        limits.Validate();

        if (envelope.Sequence == 0)
        {
            throw new InvalidDataException(
                "Command sequence must be greater than zero.");
        }

        if (envelope.Commands is null ||
            envelope.Commands.Count == 0 ||
            envelope.Commands.Count > limits.MaxCommandsPerBatch)
        {
            throw new InvalidDataException(
                "Invalid command count.");
        }

        var commands = new CommandData[envelope.Commands.Count];

        for (var i = 0; i < commands.Length; i++)
        {
            var command = envelope.Commands[i];

            if (command is null)
            {
                throw new InvalidDataException(
                    "Command cannot be null.");
            }

            var data = registry.SerializeCommand(command);

            commands[i] = new CommandData(
                data.Type,
                data.Payload);
        }

        var dataEnvelope = new EnvelopeData(
            envelope.Sequence,
            envelope.TargetTick.Value,
            commands);

        var payload = JsonSerializer.SerializeToUtf8Bytes(
            dataEnvelope);

        if (payload.Length > limits.MaxPayloadBytes)
        {
            throw new InvalidDataException(
                "Command payload exceeds the configured limit.");
        }

        return payload;
    }

    public static NetworkCommandEnvelope Deserialize(
        ReadOnlyMemory<byte> payload,
        ReplayCommandRegistry registry,
        NetworkCommandLimits limits)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(limits);

        limits.Validate();

        if (payload.IsEmpty ||
            payload.Length > limits.MaxPayloadBytes)
        {
            throw new InvalidDataException(
                "Invalid command payload size.");
        }

        try
        {
            using var document = JsonDocument.Parse(
                payload,
                new JsonDocumentOptions
                {
                    MaxDepth = 16
                });

            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException(
                    "Invalid command envelope.");
            }

            var sequence = ReadUInt64(root, "Sequence");

            if (sequence == 0)
            {
                throw new InvalidDataException(
                    "Command sequence must be greater than zero.");
            }

            var targetTick = new Tick(
                ReadUInt64(root, "TargetTick"));

            if (!root.TryGetProperty(
                    "Commands",
                    out var commandsElement) ||
                commandsElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException(
                    "Command list is missing or invalid.");
            }

            var count = commandsElement.GetArrayLength();

            if (count == 0 ||
                count > limits.MaxCommandsPerBatch)
            {
                throw new InvalidDataException(
                    "Invalid command count.");
            }

            var commands = new ICommand[count];

            var index = 0;

            foreach (var element in commandsElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException(
                        "Invalid command entry.");
                }

                var type = ReadString(element, "Type");
                var commandPayload = ReadString(element, "Payload");

                commands[index++] = registry.DeserializeCommand(
                    new ReplayCommandData(
                        type,
                        commandPayload));
            }

            return new NetworkCommandEnvelope(
                sequence,
                targetTick,
                Array.AsReadOnly(commands));
        }
        catch (Exception exception)
            when (exception is JsonException or ArgumentException)
        {
            throw new InvalidDataException(
                "Invalid network command payload.",
                exception);
        }
    }

    private static ulong ReadUInt64(
        JsonElement element,
        string property)
    {
        if (!element.TryGetProperty(property, out var value) ||
            value.ValueKind != JsonValueKind.Number ||
            !value.TryGetUInt64(out var result))
        {
            throw new InvalidDataException(
                $"Invalid command property '{property}'.");
        }

        return result;
    }

    private static string ReadString(
        JsonElement element,
        string property)
    {
        if (!element.TryGetProperty(property, out var value) ||
            value.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException(
                $"Invalid command property '{property}'.");
        }

        var result = value.GetString();

        if (string.IsNullOrWhiteSpace(result))
        {
            throw new InvalidDataException(
                $"Empty command property '{property}'.");
        }

        return result;
    }

    private sealed record EnvelopeData(
        ulong Sequence,
        ulong TargetTick,
        CommandData[] Commands);

    private sealed record CommandData(
        string Type,
        string Payload);
}