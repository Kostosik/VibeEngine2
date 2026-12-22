using Engine.Core.Diagnostics;

namespace Engine.Core.Logging;

public interface ILogger
{
    bool IsEnabled(DiagnosticLevel level) => true;

    void Trace(string message);
    void Debug(string message);
    void Info(string message);
    void Warning(string message);
    void Error(string message);
    void Critical(string message);

    void Log(
        DiagnosticLevel level,
        string message,
        Exception? exception = null)
    {
        if (!Enum.IsDefined(level))
        {
            throw new ArgumentOutOfRangeException(
                nameof(level));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(
            message);

        if (!IsEnabled(level))
        {
            return;
        }

        if (exception is not null)
        {
            message = $"{message}{Environment.NewLine}{exception}";
        }

        switch (level)
        {
            case DiagnosticLevel.Trace:
                Trace(message);
                break;

            case DiagnosticLevel.Debug:
                Debug(message);
                break;

            case DiagnosticLevel.Info:
                Info(message);
                break;

            case DiagnosticLevel.Warning:
                Warning(message);
                break;

            case DiagnosticLevel.Error:
                Error(message);
                break;

            case DiagnosticLevel.Critical:
                Critical(message);
                break;
        }
    }
}