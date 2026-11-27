using Vibrissa.Source;

namespace Vibrissa.Logging;

public interface IDiagnosticsLogger
{
    void LogDiagnostic(DiagnosticAt diagnostic, IEnumerable<ISourceProvider>? sourceProviders);
    void LogDiagnostic(Diagnostic diagnostic, IEnumerable<ISourceProvider>? sourceProviders);
}
