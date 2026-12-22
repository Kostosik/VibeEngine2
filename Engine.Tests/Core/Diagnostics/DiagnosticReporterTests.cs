using Engine.Core.Diagnostics;


namespace Engine.Tests.Core.Diagnostics;

public sealed class DiagnosticReporterTests
{
    [Fact]
    public void DisabledLevelDoesNotReport()
    {
        var sink = new FilteredSink();

        var reporter = new DiagnosticReporter(
            sink,
            "TEST");

        Assert.False(
            reporter.IsEnabled(DiagnosticLevel.Debug));

        reporter.Debug("001", "Debug message.");

        Assert.Empty(sink.Collector.Diagnostics);
    }

    [Fact]
    public void EnabledLevelReportsDiagnostic()
    {
        var sink = new FilteredSink();

        var reporter = new DiagnosticReporter(
            sink,
            "TEST");

        Assert.True(
            reporter.IsEnabled(DiagnosticLevel.Warning));

        reporter.Warning("001", "Warning message.");

        var diagnostic = Assert.Single(
            sink.Collector.Diagnostics);

        Assert.Equal("TEST.001", diagnostic.Code);
        Assert.Equal(DiagnosticLevel.Warning, diagnostic.Level);
    }

    [Fact]
    public void NullSinkDisablesAllLevels()
    {
        var reporter = new DiagnosticReporter(
            NullDiagnosticSink.Instance,
            "TEST");

        foreach (var level in Enum.GetValues<DiagnosticLevel>())
        {
            Assert.False(reporter.IsEnabled(level));
        }

        reporter.Error("001", "Ignored message.");
    }

    [Fact]
    public void DisabledReporterStillValidatesArguments()
    {
        var reporter = new DiagnosticReporter(
            NullDiagnosticSink.Instance,
            "TEST");

        Assert.Throws<ArgumentException>(
            () => reporter.Debug("", "Message."));
    }

    private sealed class FilteredSink : IDiagnosticSink
    {
        public DiagnosticCollector Collector { get; } =
            new();

        public bool IsEnabled(DiagnosticLevel level)
        {
            return level >= DiagnosticLevel.Warning;
        }

        public void Report(Diagnostic diagnostic)
        {
            Collector.Report(diagnostic);
        }
    }

    [Fact]
    public void Warning_AddsSourceToCode()
    {
        var collector = new DiagnosticCollector();

        var reporter = new DiagnosticReporter(
            collector,
            "ECS");

        reporter.Warning(
            "001",
            "Entity does not exist.");

        var diagnostic = Assert.Single(
            collector.Diagnostics);

        Assert.Equal(
            DiagnosticLevel.Warning,
            diagnostic.Level);

        Assert.Equal(
            "ECS.001",
            diagnostic.Code);

        Assert.Equal(
            "Entity does not exist.",
            diagnostic.Message);
    }

    [Fact]
    public void Error_CreatesErrorDiagnostic()
    {
        var collector = new DiagnosticCollector();

        var reporter = new DiagnosticReporter(
            collector,
            "WORLD");

        reporter.Error(
            "002",
            "Chunk is invalid.");

        var diagnostic = Assert.Single(
            collector.Diagnostics);

        Assert.Equal(
            DiagnosticLevel.Error,
            diagnostic.Level);

        Assert.Equal(
            "WORLD.002",
            diagnostic.Code);
    }

    [Fact]
    public void EmptySource_Throws()
    {
        var collector = new DiagnosticCollector();

        Assert.Throws<ArgumentException>(
            () => new DiagnosticReporter(
                collector,
                ""));
    }
}