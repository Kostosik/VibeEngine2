using Engine.Core.Diagnostics;


namespace Engine.Tests.Core.Diagnostics;

public sealed class CompositeDiagnosticSinkTests
{
    [Fact]
    public void ConstructorProtectsSinkArray()
    {
        var collector = new DiagnosticCollector();

        IDiagnosticSink[] sinks = { collector };

        var composite = new CompositeDiagnosticSink(sinks);

        sinks[0] = NullDiagnosticSink.Instance;

        composite.Report(new Diagnostic(
            DiagnosticLevel.Error,
            "TEST",
            "Message"));

        Assert.Single(collector.Diagnostics);
    }

    [Fact]
    public void ReportSkipsDisabledSinks()
    {
        var disabled = new DisabledSink();
        var collector = new DiagnosticCollector();

        var composite = new CompositeDiagnosticSink(
            disabled,
            collector);

        Assert.True(
            composite.IsEnabled(DiagnosticLevel.Error));

        composite.Report(new Diagnostic(
            DiagnosticLevel.Error,
            "TEST",
            "Message"));

        Assert.Single(collector.Diagnostics);
    }

    [Fact]
    public void EmptyCompositeIsDisabled()
    {
        var composite = new CompositeDiagnosticSink();

        Assert.False(
            composite.IsEnabled(DiagnosticLevel.Error));
    }

    [Fact]
    public void ConstructorRejectsNullSink()
    {
        Assert.Throws<ArgumentNullException>(
            () => new CompositeDiagnosticSink(
                new IDiagnosticSink[] { null! }));
    }

    private sealed class DisabledSink : IDiagnosticSink
    {
        public bool IsEnabled(DiagnosticLevel level)
        {
            return false;
        }

        public void Report(Diagnostic diagnostic)
        {
            throw new InvalidOperationException(
                "Disabled sink must not receive diagnostics.");
        }
    }

    [Fact]
    public void Report_ForwardsDiagnosticToAllSinks()
    {
        var first = new DiagnosticCollector();
        var second = new DiagnosticCollector();

        var sink = new CompositeDiagnosticSink(
            first,
            second);

        var diagnostic = new Diagnostic(
            DiagnosticLevel.Error,
            "TEST001",
            "Test error.");

        sink.Report(diagnostic);

        Assert.Single(first.Diagnostics);
        Assert.Single(second.Diagnostics);

        Assert.Equal(diagnostic, first.Diagnostics[0]);
        Assert.Equal(diagnostic, second.Diagnostics[0]);
    }
}