using Engine.Core.Application;
using Engine.Core.Time;
using Engine.Hosting.Server;
using Engine.Runtime;

namespace Engine.Tests.Hosting;

public sealed class DedicatedServerHostOptionsTests
{
    [Fact]
    public void DefaultOptionsPreserveExistingBehavior()
    {
        var options = new DedicatedServerHostOptions();

        Assert.Equal(
            TimeSpan.FromMilliseconds(250),
            options.MaximumFrameDelta);

        Assert.Equal(
            8,
            options.MaximumFixedStepsPerUpdate);

        Assert.False(options.RuntimeOptions.ToolingEnabled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ServerOptionsRespectRuntimeConfiguration(
        bool overrideSettings)
    {
        var runtimeOptions = new EngineRuntimeOptions
        {
            ToolingEnabled = false,

            GameLoop = new GameLoopOptions
            {
                MaxFrameDelta =
                    Duration.FromMilliseconds(150),

                MaxFixedStepsPerFrame = 4
            }
        };

        var options = overrideSettings
            ? new DedicatedServerHostOptions
            {
                RuntimeOptions = runtimeOptions,
                MaximumFrameDelta =
                    TimeSpan.FromMilliseconds(300),
                MaximumFixedStepsPerUpdate = 12
            }
            : new DedicatedServerHostOptions
            {
                RuntimeOptions = runtimeOptions
            };

        Assert.Equal(
            TimeSpan.FromMilliseconds(
                overrideSettings ? 300 : 150),
            options.MaximumFrameDelta);

        Assert.Equal(
            overrideSettings ? 12 : 4,
            options.MaximumFixedStepsPerUpdate);
    }
}