namespace Engine.Core.Diagnostics;

public interface IDiagnosticSink
{
    bool IsEnabled(DiagnosticLevel level) => true;

    void Report(Diagnostic diagnostic);
}