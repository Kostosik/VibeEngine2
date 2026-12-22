namespace Engine.Core.Diagnostics;

public sealed class CompositeDiagnosticSink : IDiagnosticSink
{
    private readonly IDiagnosticSink[] _sinks;

    public CompositeDiagnosticSink(
        params IDiagnosticSink[] sinks)
    {
        ArgumentNullException.ThrowIfNull(sinks);

        _sinks = (IDiagnosticSink[])sinks.Clone();

        foreach (var sink in _sinks)
        {
            ArgumentNullException.ThrowIfNull(sink);
        }
    }

    public bool IsEnabled(DiagnosticLevel level)
    {
        foreach (var sink in _sinks)
        {
            if (sink.IsEnabled(level))
            {
                return true;
            }
        }

        return false;
    }

    public void Report(Diagnostic diagnostic)
    {
        foreach (var sink in _sinks)
        {
            if (sink.IsEnabled(diagnostic.Level))
            {
                sink.Report(diagnostic);
            }
        }
    }
}