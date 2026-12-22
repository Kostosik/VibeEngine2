using Engine.Core.Diagnostics;

namespace Engine.Core.Logging;

public sealed class NullLogger : ILogger
{
    public static NullLogger Instance { get; } =
        new();

    private NullLogger()
    {
    }

    public bool IsEnabled(DiagnosticLevel level) =>
        false;

    public void Trace(string message) { }

    public void Debug(string message) { }

    public void Info(string message) { }

    public void Warning(string message) { }

    public void Error(string message) { }

    public void Critical(string message) { }

    public void Log(
        DiagnosticLevel level,
        string message,
        Exception? exception = null)
    {
    }
}