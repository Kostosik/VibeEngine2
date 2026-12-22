using Engine.Core.Logging;

namespace Engine.Core.Diagnostics;

public sealed class DiagnosticLogger : IDiagnosticSink
{
    private readonly ILogger _logger;

    public DiagnosticLogger(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);

        _logger = logger;
    }

    public bool IsEnabled(DiagnosticLevel level)
    {
        return _logger.IsEnabled(level);
    }

    public void Report(Diagnostic diagnostic)
    {
        if (!Enum.IsDefined(diagnostic.Level))
        {
            throw new ArgumentOutOfRangeException(
                nameof(diagnostic),
                diagnostic.Level,
                "Unknown diagnostic level.");
        }

        if (!IsEnabled(diagnostic.Level))
        {
            return;
        }

        var message =
            $"[{diagnostic.Code}] {diagnostic.Message}";

        _logger.Log(
            diagnostic.Level,
            message,
            diagnostic.Exception);
    }
}