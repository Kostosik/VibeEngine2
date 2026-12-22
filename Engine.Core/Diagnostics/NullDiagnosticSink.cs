namespace Engine.Core.Diagnostics;

public sealed class NullDiagnosticSink : IDiagnosticSink
{
    public static NullDiagnosticSink Instance { get; } =
        new();

    private NullDiagnosticSink()
    {
    }

    public bool IsEnabled(DiagnosticLevel level)
    {
        return false;
    }

    public void Report(Diagnostic diagnostic)
    {
    }
}