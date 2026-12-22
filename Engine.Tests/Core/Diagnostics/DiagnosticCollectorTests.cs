using Engine.Core.Diagnostics;

namespace Engine.Tests.Core.Diagnostics;
public sealed class DiagnosticCollectorTests
{
    [Fact]
    public void BoundedCollectorPreservesLatestDiagnostics()
    {
        var collector = new DiagnosticCollector(3);

        for (var i = 0; i < 10; i++)
        {
            collector.Report(new Diagnostic(
                DiagnosticLevel.Info,
                i.ToString(),
                "Message"));
        }

        Assert.Equal(3, collector.Count);

        Assert.Equal(
            new[] { "7", "8", "9" },
            collector.Diagnostics.Select(d => d.Code));

        Assert.Equal("7", collector.Diagnostics[0].Code);
        Assert.Equal("9", collector.Diagnostics[2].Code);
    }

    [Fact]
    public void ClearAllowsBoundedCollectorReuse()
    {
        var collector = new DiagnosticCollector(2);

        for (var i = 0; i < 5; i++)
        {
            collector.Report(new Diagnostic(
                DiagnosticLevel.Info,
                i.ToString(),
                "Message"));
        }

        collector.Clear();

        Assert.Empty(collector.Diagnostics);

        collector.Report(new Diagnostic(
            DiagnosticLevel.Info,
            "NEW",
            "Message"));

        var diagnostic = Assert.Single(
            collector.Diagnostics);

        Assert.Equal("NEW", diagnostic.Code);
    }

    [Fact]
    public void DiagnosticsDoesNotExposeMutableStorage()
    {
        var collector = new DiagnosticCollector();

        Assert.False(
            collector.Diagnostics is IList<Diagnostic>);

        Assert.Same(
            collector.Diagnostics,
            collector.Diagnostics);
    }

    [Fact]
    public void ConstructorRejectsInvalidLimit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new DiagnosticCollector(0));
    }

    [Fact]
    public void Report_AddsDiagnostic() { var collector = new DiagnosticCollector(); var diagnostic = new Diagnostic(DiagnosticLevel.Warning, "TEST001", "Test warning."); collector.Report(diagnostic); Assert.Single(collector.Diagnostics); Assert.Equal(diagnostic, collector.Diagnostics[0]); }
    [Fact] public void Clear_RemovesDiagnostics() { var collector = new DiagnosticCollector(); collector.Report(new Diagnostic(DiagnosticLevel.Error, "TEST001", "Test error.")); collector.Clear(); Assert.Empty(collector.Diagnostics); Assert.Equal(0, collector.Count); }
}