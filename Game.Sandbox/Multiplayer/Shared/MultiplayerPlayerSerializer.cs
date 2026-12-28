using Engine.Serialization.Binary;

namespace Game.Sandbox.Multiplayer.Shared;

public sealed class MultiplayerPlayerSerializer
    : IBinarySerializer<MultiplayerPlayer>
{
    public void Serialize(
        ref SerializationWriter writer,
        MultiplayerPlayer value)
    {
        writer.WriteUInt64(value.ClientId);
    }

    public MultiplayerPlayer Deserialize(
        ref SerializationReader reader)
    {
        return new MultiplayerPlayer(
            reader.ReadUInt64());
    }
}