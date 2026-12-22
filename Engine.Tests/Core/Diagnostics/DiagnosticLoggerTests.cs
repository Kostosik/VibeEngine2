using Engine.Core.Diagnostics;
using Engine.Core.Logging;

namespace Engine.Tests.Core.Diagnostics;

public sealed class DiagnosticLoggerTests
{
    [Theory]
    [InlineData(DiagnosticLevel.Trace)]
    [InlineData(DiagnosticLevel.Debug)]
    [InlineData(DiagnosticLevel.Info)]
    [InlineData(DiagnosticLevel.Warning)]
    [InlineData(DiagnosticLevel.Error)]
    [InlineData(DiagnosticLevel.Critical)]
    public void ReportPreservesLevel(
        DiagnosticLevel level)
    {
        var logger = new TestLogger();
        var sink = new DiagnosticLogger(logger);

        sink.Report(new Diagnostic(
            level,
            "TEST.001",
            "Message"));

        Assert.Equal(level, logger.LastLevel);

        Assert.Equal(
            "[TEST.001] Message",
            logger.LastMessage);
    }

    [Fact]
    public void ReportPreservesExceptionInformation()
    {
        var logger = new TestLogger();
        var sink = new DiagnosticLogger(logger);

        var exception = new InvalidOperationException(
            "Operation failed.");

        sink.Report(new Diagnostic(
            DiagnosticLevel.Error,
            "TEST.001",
            "Message",
            exception));

        Assert.NotNull(logger.LastMessage);

        Assert.Contains(
            exception.ToString(),
            logger.LastMessage);
    }

    [Fact]
    public void DisabledLoggerDoesNotReceiveDiagnostic()
    {
        var logger = new TestLogger
        {
            Enabled = false
        };

        var sink = new DiagnosticLogger(logger);

        Assert.False(
            sink.IsEnabled(DiagnosticLevel.Error));

        sink.Report(new Diagnostic(
            DiagnosticLevel.Error,
            "TEST.001",
            "Message"));

        Assert.Null(logger.LastMessage);
    }

    [Fact]
    public void NullLoggerDisablesDiagnosticReporter()
    {
        var sink = new DiagnosticLogger(
            NullLogger.Instance);

        var reporter = new DiagnosticReporter(
            sink,
            "TEST");

        foreach (var level in
                 Enum.GetValues<DiagnosticLevel>())
        {
            Assert.False(reporter.IsEnabled(level));
        }
    }

    [Fact]
    public void ConstructorRejectsNullLogger()
    {
        Assert.Throws<ArgumentNullException>(
            () => new DiagnosticLogger(null!));
    }

    private sealed class TestLogger : ILogger
    {
        public bool Enabled { get; set; } = true;

        public DiagnosticLevel LastLevel { get; private set; }

        public string? LastMessage { get; private set; }

        public bool IsEnabled(DiagnosticLevel level) =>
            Enabled;

        public void Trace(string message) =>
            Write(DiagnosticLevel.Trace, message);

        public void Debug(string message) =>
            Write(DiagnosticLevel.Debug, message);

        public void Info(string message) =>
            Write(DiagnosticLevel.Info, message);

        public void Warning(string message) =>
            Write(DiagnosticLevel.Warning, message);

        public void Error(string message) =>
            Write(DiagnosticLevel.Error, message);

        public void Critical(string message) =>
            Write(DiagnosticLevel.Critical, message);

        private void Write(
            DiagnosticLevel level,
            string message)
        {
            LastLevel = level;
            LastMessage = message;
        }
    }
}