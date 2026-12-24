using Engine.Networking.GameSessions.Participants;

namespace Engine.Tests.Networking.GameSessions;

public sealed class ParticipantIdTests
{
    [Fact]
    public void ParticipantId_UsesNonZeroIdentity()
    {
        Assert.False(default(ParticipantId).IsValid);
        Assert.Equal(default, ParticipantId.Invalid);

        var first = new ParticipantId(1);
        var second = new ParticipantId(2);

        Assert.True(first.IsValid);
        Assert.True(second.IsValid);

        Assert.Equal(new ParticipantId(1), first);
        Assert.NotEqual(first, second);
    }
}